#pragma once

#include "server/ServerBase.h"
#include "http/HttpService.h"
#include "server/login/LoginAuthValidationResult.h"

#include <chrono>
#include <memory>
#include <optional>
#include <unordered_set>
#include <unordered_map>

namespace de::server::engine
{
	// Owns the public login endpoint; managed Login runtime owns the permanent account-to-Gate directory.
	class LoginServer : public ServerBase
	{
	public:
		LoginServer(std::string serverId, std::string configPath, const config::ClusterConfig& clusterConfig);
		~LoginServer() override;
		void Init() override;
		void Uninit() override;

	private:
		struct PendingLogin
		{
			std::string requestID;
			std::string account;
			std::string gateServerId;
			std::chrono::steady_clock::time_point deadline;
			HttpService::ResponseCallback callback;
		};
		struct RequestHistory
		{
			std::string account;
			std::chrono::steady_clock::time_point retryUntil;
		};

		const config::TelnetConfig& GetTelnetConfig() const override;
		const config::NetworkConfig& GetInnerNetworkConfig() const override;
		void OnInnerRegistered(const std::string& serverId) override;
		void OnInnerDisconnect(const std::string& serverId) override;
		void OnPerformanceSample(const ProcessPerformanceSnapshot& snapshot) override;
		void OnInnerMessage(const std::string& serverId, std::uint32_t messageId, const std::vector<std::byte>& data) override;
		void FinishPerformanceSample();
		void ConnectToCluster();
		void TryNotifyReady();
		void TryOpenLogin();
		bool AreAllGateSessionsRegistered();
		void OnMaintenanceTimer(TimerManager::TimerID timerId);
		void HandleHttpRequest(const HttpRequest& request, HttpService::ResponseCallback callback);
		void OnAuthValidated(const std::shared_ptr<PendingLogin>& request, const LoginAuthValidationResult& result);
		void HandlePrepareResponse(const std::string& serverId, const std::vector<std::byte>& data);
		bool IsCurrentRequest(const std::shared_ptr<PendingLogin>& request) const;
		void CompleteRequest(const std::shared_ptr<PendingLogin>& request, HttpResponse response);
		void FailRequest(const std::shared_ptr<PendingLogin>& request, int statusCode, const std::string& code, const std::string& error);
		static HttpResponse BuildFailure(int statusCode, const std::string& code, const std::string& error, const std::string& requestID);

		struct OnlineSample
		{
			ProcessPerformanceSnapshot snapshot;
			std::chrono::steady_clock::time_point deadline;
			std::unordered_set<std::string> pendingGates;
			std::uint64_t total = 0;
		};
		std::optional<OnlineSample> onlineSample_;
		config::LoginConfig config_;
		std::unique_ptr<HttpService> httpService_;
		std::unordered_map<std::string, std::shared_ptr<PendingLogin>> pendingRequests_;
		std::unordered_map<std::string, std::string> pendingAccounts_;
		// Keep retired identities for this Login lifetime so an expired GUID cannot allocate another session.
		std::unordered_map<std::string, RequestHistory> requestHistory_;
		std::optional<TimerManager::TimerID> maintenanceTimerId_;
		bool readyNotified_ = false;
		bool openLoginGranted_ = false;
		bool loginOpen_ = false;
	};
}
