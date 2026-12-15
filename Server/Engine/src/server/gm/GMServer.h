#pragma once

#include "server/ServerBase.h"
#include "config/ClusterConfig.h"

#include <memory>
#include <string>
#include <string_view>
#include <unordered_map>
#include <unordered_set>

namespace de::server::engine
{
	class GMHttpHandler;
	class HttpService;
	class PerformanceHistory;

	class GMServer : public ServerBase
	{
	public:
		GMServer(std::string serverId, std::string configPath, const config::ClusterConfig& clusterConfig);
		~GMServer() override;
		void Init() override;
		void Uninit() override;

	private:
		const config::TelnetConfig& GetTelnetConfig() const override;
		const config::NetworkConfig& GetInnerNetworkConfig() const override;
		void OnPerformanceSample(const ProcessPerformanceSnapshot& snapshot) override;
		void RecordPerformance(const std::string& serverId, const ProcessPerformanceSnapshot& snapshot);
		void OnInnerRegistered(const std::string& serverId) override;
		void OnInnerMessage(const std::string& serverId, std::uint32_t messageId, const std::vector<std::byte>& data) override;
		void OnInnerDisconnect(const std::string& serverId) override;
		TelnetCommandResult OnTelnetCommand(std::uint64_t sessionId, std::string_view commandLine) override;
		void HandleHeartBeatWithDataNtf(const std::string& serverId, const std::vector<std::byte>& data);
		void HandleGameReadyNtf(const std::string& serverId);
		void HandleGameNetworkReadyNtf(const std::string& serverId);
		void HandleStubDistributeGateAck(const std::string& serverId);
		void HandleGmTotalEntityCountRsp(const std::string& serverId, const std::vector<std::byte>& data);
		void InitHttp();
		void UninitHttp();
		void TryDistributeStubs();
		void TryNotifyAllNodeReady();
		void TryNotifyOpenGate();
		void TryNotifyOpenLogin();
		TelnetCommandResult BeginTotalEntityCountCommand(std::uint64_t sessionId);
		void CompleteTotalEntityCountCommand(std::uint64_t requestId, std::string response);
		void FailTotalEntityCountCommand(std::uint64_t requestId, std::string response);
		std::vector<std::string> GetGameServerIds() const;

		struct PendingGmCommand
		{
			std::uint64_t requestId = 0;
			std::uint64_t telnetSessionId = 0;
			TimerManager::TimerID timeoutTimerId = 0;
		};

		config::GMConfig config_;
		std::unique_ptr<PerformanceHistory> history_;
		std::optional<TimerManager::TimerID> flushTimerId_;
		std::unique_ptr<GMHttpHandler> httpHandler_;
		std::unique_ptr<HttpService> httpService_;
		std::unordered_set<std::string> registeredNodeServerIds_;
		std::unordered_set<std::string> readyGameServerIds_;
		std::unordered_set<std::string> networkReadyGameServerIds_;
		std::unordered_set<std::string> stubDistributeReadyGateServerIds_;
		std::unordered_set<std::string> clientReadyGateServerIds_;
		std::unordered_map<std::uint64_t, PendingGmCommand> pendingGmCommands_;
		std::uint64_t nextGmCommandRequestId_ = 1;
		bool allNodeReadyNotified_ = false;
		bool stubDistributeNotified_ = false;
		bool openGateNotified_ = false;
		bool loginReady_ = false;
		bool openLoginNotified_ = false;
		bool loginOpened_ = false;
	};
}
