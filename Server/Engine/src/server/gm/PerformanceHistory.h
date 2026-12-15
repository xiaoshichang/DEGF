#pragma once

#include "core/ProcessPerformance.h"
#include "http/HttpService.h"

#include <boost/json/fwd.hpp>

#include <filesystem>
#include <map>
#include <string>

namespace de::server::engine
{
	boost::json::object BuildPerformanceJson(const std::string& serverId, const ProcessPerformanceSnapshot& snapshot);

	// File operations and pending samples share one serial queue. HTTP replies return to the GM I/O thread.
	class PerformanceHistory
	{
	public:
		PerformanceHistory(asio::io_context& io, std::filesystem::path directory);
		~PerformanceHistory();

		void Record(const std::string& serverId, ProcessPerformanceSnapshot snapshot);
		void Flush();
		void Query(std::uint64_t minutes, std::uint64_t end, std::uint64_t since, HttpService::ResponseCallback callback);

	private:
		std::filesystem::path MinuteFile(std::uint64_t minute) const;
		void WriteMinute(std::uint64_t minute, const std::string& rows) const;
		std::string ReadHistory(std::uint64_t minutes, std::uint64_t end, std::uint64_t since) const;

		asio::io_context& io_;
		std::filesystem::path directory_;
		std::map<std::uint64_t, std::string> pending_;
		std::map<std::uint64_t, std::uint64_t> changed_;
		const std::uint64_t started_ = UnixTimeMilliseconds();
		std::uint64_t revision_ = started_;
		asio::thread_pool worker_{ 1 };
	};
}
