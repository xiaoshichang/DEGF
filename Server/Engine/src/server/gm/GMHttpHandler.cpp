#include "server/gm/GMHttpHandler.h"

#include "server/gm/PerformanceHistory.h"
#include "PerformanceDashboard.generated.h"

#include <boost/json.hpp>

#include <charconv>
#include <string_view>
#include <utility>

namespace de::server::engine
{
	namespace
	{
		struct HistoryQuery
		{
			std::uint64_t minutes = 60;
			std::uint64_t end = 0;
			std::uint64_t since = 0;
		};

		bool ParseHistoryQuery(std::string_view query, HistoryQuery& result)
		{
			while (!query.empty())
			{
				const auto separator = query.find('&');
				const auto pair = query.substr(0, separator);
				const auto equal = pair.find('=');
				if (equal == std::string_view::npos)
				{
					return false;
				}
				const auto key = pair.substr(0, equal);
				const auto value = pair.substr(equal + 1);
				auto* target = key == "minutes" ? &result.minutes : key == "end" ? &result.end : key == "since" ? &result.since : nullptr;
				if (!target)
				{
					return false;
				}
				const auto parsed = std::from_chars(value.data(), value.data() + value.size(), *target);
				if (parsed.ec != std::errc{} || parsed.ptr != value.data() + value.size())
				{
					return false;
				}
				query.remove_prefix(separator == std::string_view::npos ? query.size() : separator + 1);
			}
			return result.minutes > 0 && result.minutes <= 1440
				&& (!result.end || (result.end >= result.minutes * 60000 && result.end <= UnixTimeMilliseconds()));
		}
	}

	GMHttpHandler::GMHttpHandler(std::string serverId, const config::ClusterConfig& clusterConfig, PerformanceHistory& history)
		: serverId_(std::move(serverId)), clusterConfig_(clusterConfig), history_(history)
	{
	}

	void GMHttpHandler::HandleRequest(const HttpRequest& request, HttpService::ResponseCallback callback) const
	{
		if (request.method != "GET")
		{
			callback({ 405, "Method Not Allowed", "application/json", R"({"error":"method not allowed"})" });
			return;
		}

		const std::string_view target(request.target);
		const auto separator = target.find('?');
		const auto path = target.substr(0, separator);
		if (path == "/performance" || path == "/api/performance")
		{
			callback({ 200, "OK", "application/json; charset=utf-8", BuildPerformanceResponse() });
		}
		else if (path == "/performance/dashboard" || path == "/api/performance/dashboard")
		{
			callback({ 200, "OK", "text/html; charset=utf-8", dashboard::html });
		}
		else if (path == "/performance/dashboard.js")
		{
			callback({ 200, "OK", "text/javascript; charset=utf-8", dashboard::script });
		}
		else if (path == "/api/performance/history")
		{
			HistoryQuery query;
			if (separator != std::string_view::npos && !ParseHistoryQuery(target.substr(separator + 1), query))
			{
				callback({ 400, "Bad Request", "application/json", R"({"error":"expected minutes=1..1440, optional end (past Unix ms) and since"})" });
				return;
			}
			history_.Query(query.minutes, query.end, query.since, std::move(callback));
		}
		else
		{
			callback({ 404, "Not Found", "application/json", R"({"error":"not found"})" });
		}
	}

	void GMHttpHandler::UpdateNodePerformanceSnapshot(const std::string& serverId, const ProcessPerformanceSnapshot& snapshot)
	{
		latestNodePerformanceSnapshots_[serverId] = snapshot;
	}

	void GMHttpHandler::ClearNodePerformanceSnapshot(const std::string& serverId)
	{
		latestNodePerformanceSnapshots_.erase(serverId);
	}

	std::string GMHttpHandler::BuildPerformanceResponse() const
	{
		boost::json::object nodes;
		auto add = [&](const std::string& id, const char* role)
		{
			const auto it = latestNodePerformanceSnapshots_.find(id);
			const auto snapshot = it == latestNodePerformanceSnapshots_.end() ? ProcessPerformanceSnapshot{} : it->second;
			auto row = BuildPerformanceJson(id, snapshot);
			row["role"] = role;
			nodes.emplace(id, std::move(row));
		};
		add(serverId_, "GM");
		add(std::string(config::GetCanonicalLoginServerId()), "Login");
		for (const auto& gate : clusterConfig_.gate)
		{
			add(gate.first, "Gate");
		}
		for (const auto& game : clusterConfig_.game)
		{
			add(game.first, "Game");
		}
		return boost::json::serialize(boost::json::object{
			{ "enabled", clusterConfig_.performance.enabled }, { "nodes", std::move(nodes) }
		});
	}
}
