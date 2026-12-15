#include "server/gm/PerformanceHistory.h"

#include "core/Logger.h"

#include <boost/json.hpp>

#include <algorithm>
#include <ctime>
#include <fstream>
#include <sstream>
#include <stdexcept>

namespace de::server::engine
{
	namespace
	{
		constexpr std::uint64_t kMinuteMs = 60000;
		constexpr std::uint64_t kDayMinutes = 1440;

		std::string ReadFile(const std::filesystem::path& file)
		{
			std::ifstream input(file, std::ios::binary);
			if (!input)
			{
				if (!std::filesystem::exists(file))
				{
					return {};
				}
				throw std::runtime_error("Cannot open " + file.u8string());
			}
			input.exceptions(std::ios::badbit);
			return std::string(std::istreambuf_iterator<char>(input), {});
		}
	}

	boost::json::object BuildPerformanceJson(const std::string& serverId, const ProcessPerformanceSnapshot& snapshot)
	{
		boost::json::object row{
			{ "serverId", serverId }, { "timestampMs", snapshot.timestampMs }, { "workingSetBytes", snapshot.workingSetBytes },
			{ "cpuUsagePercent", nullptr }
		};
		if (snapshot.cpuBasisPoints)
		{
			row["cpuUsagePercent"] = *snapshot.cpuBasisPoints / 100.0;
		}
		if (snapshot.sessionCount)
		{
			row["sessionCount"] = *snapshot.sessionCount;
		}
		if (snapshot.entityCount)
		{
			row["entityCount"] = *snapshot.entityCount;
		}
		if (snapshot.avatarCount)
		{
			row["avatarCount"] = *snapshot.avatarCount;
		}
		if (snapshot.spaceCount)
		{
			row["spaceCount"] = *snapshot.spaceCount;
		}
		if (snapshot.onlineCount)
		{
			row["onlineCount"] = *snapshot.onlineCount;
		}
		return row;
	}

	PerformanceHistory::PerformanceHistory(asio::io_context& io, std::filesystem::path directory)
		: io_(io), directory_(std::move(directory))
	{
	}

	PerformanceHistory::~PerformanceHistory()
	{
		// Drain outstanding queries and the final flush before releasing their state.
		worker_.join();
	}

	void PerformanceHistory::Record(const std::string& serverId, ProcessPerformanceSnapshot snapshot)
	{
		asio::post(worker_, [this, serverId, snapshot]()
		{
			const auto now = UnixTimeMilliseconds();
			const auto minute = snapshot.timestampMs / kMinuteMs;
			pending_[minute] += boost::json::serialize(BuildPerformanceJson(serverId, snapshot)) + "\n";

			// Keep only minute revisions for incremental reads, including late samples for already written minutes.
			revision_ = (std::max)(revision_ + 1, now);
			// A node clock ahead of GM can place a sample beyond the end of the current rolling view.
			auto& changed = changed_[minute];
			changed = (std::max)({ changed, revision_, snapshot.timestampMs });
		});
	}

	std::filesystem::path PerformanceHistory::MinuteFile(std::uint64_t minute) const
	{
		const std::time_t seconds = static_cast<std::time_t>(minute * 60);
		std::tm utc{};
#ifdef _WIN32
		if (gmtime_s(&utc, &seconds) != 0)
#else
		if (gmtime_r(&seconds, &utc) == nullptr)
#endif
		{
			throw std::runtime_error("Invalid performance sample time.");
		}
		char name[32]{};
		std::strftime(name, sizeof(name), "%Y%m%d%H%M.jsonl", &utc);
		return directory_ / name;
	}

	void PerformanceHistory::WriteMinute(std::uint64_t minute, const std::string& rows) const
	{
		const auto file = MinuteFile(minute);
		auto temp = file;
		temp += ".tmp";
		// A restart, a late report or a flush between minute boundaries can extend the same file.
		const auto previous = ReadFile(file);
		std::ofstream output;
		output.exceptions(std::ios::failbit | std::ios::badbit);
		output.open(temp, std::ios::binary | std::ios::trunc);
		output << previous << rows;
		output.close();
		std::filesystem::rename(temp, file);
	}

	void PerformanceHistory::Flush()
	{
		asio::post(worker_, [this]()
		{
			if (pending_.empty())
			{
				return;
			}
			try
			{
				std::filesystem::create_directories(directory_);
			}
			catch (const std::exception& error)
			{
				Logger::Error("PerformanceHistory", "Cannot create archive directory: " + std::string(error.what()));
				return;
			}

			const auto cutoff = UnixTimeMilliseconds() - kDayMinutes * kMinuteMs;
			for (auto it = changed_.begin(); it != changed_.end();)
			{
				if (it->second < cutoff)
				{
					it = changed_.erase(it);
				}
				else
				{
					++it;
				}
			}
			for (auto it = pending_.begin(); it != pending_.end();)
			{
				try
				{
					WriteMinute(it->first, it->second);
					it = pending_.erase(it);
				}
				catch (const std::exception& error)
				{
					Logger::Error("PerformanceHistory", "Cannot archive UTC minute " + std::to_string(it->first) + ": " + error.what());
					++it;
				}
			}
		});
	}

	void PerformanceHistory::Query(std::uint64_t minutes, std::uint64_t end, std::uint64_t since, HttpService::ResponseCallback callback)
	{
		asio::post(worker_, [this, minutes, end, since, callback = std::move(callback)]() mutable
		{
			HttpResponse response;
			try
			{
				response.body = ReadHistory(minutes, end, since);
			}
			catch (const std::exception& error)
			{
				Logger::Error("PerformanceHistory", error.what());
				response = { 500, "Internal Server Error", "application/json", R"({"error":"history unavailable"})" };
			}
			asio::post(io_, [callback = std::move(callback), response = std::move(response)]() mutable
			{
				callback(std::move(response));
			});
		});
	}

	std::string PerformanceHistory::ReadHistory(std::uint64_t minutes, std::uint64_t end, std::uint64_t since) const
	{
		const auto now = UnixTimeMilliseconds();
		const bool incremental = since >= started_ && since <= revision_ && since + kDayMinutes * kMinuteMs >= now;
		if (!end)
		{
			end = now;
		}
		const auto start = end - minutes * kMinuteMs;
		boost::json::array samples;
		for (auto minute = start / kMinuteMs; minute <= end / kMinuteMs; ++minute)
		{
			const auto changed = changed_.find(minute);
			if (incremental && (changed == changed_.end() || changed->second <= since))
			{
				continue;
			}

			auto rows = ReadFile(MinuteFile(minute));
			if (const auto it = pending_.find(minute); it != pending_.end())
			{
				rows += it->second;
			}
			std::istringstream stream(std::move(rows));
			std::string line;
			while (std::getline(stream, line))
			{
				auto sample = boost::json::parse(line);
				const auto timestamp = sample.at("timestampMs").to_number<std::uint64_t>();
				if (timestamp >= start && timestamp <= end)
				{
					samples.push_back(std::move(sample));
				}
			}
		}
		boost::json::object result{
			{ "start", start }, { "end", end }, { "revision", revision_ }, { "incremental", incremental }
		};
		result.emplace("samples", std::move(samples));
		return boost::json::serialize(result);
	}
}
