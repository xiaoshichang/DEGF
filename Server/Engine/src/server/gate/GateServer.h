#pragma once

#include "server/ServerBase.h"
#include "config/ClusterConfig.h"
#include "network/client/ClientNetworkSession.h"
#include "network/protocal/LoginAdmission.h"

#include <memory>
#include <vector>
#include <optional>
#include <chrono>
#include <unordered_map>

namespace de::server::engine
{
	namespace network
	{
		class ClientNetwork;
	}

	class GateServer : public ServerBase
	{
public:
		GateServer(std::string serverId, std::string configPath, const config::ClusterConfig& clusterConfig);
		~GateServer() override;
		void Init() override;
		void Uninit() override;

	private:
		const config::TelnetConfig& GetTelnetConfig() const override;
		const config::NetworkConfig& GetInnerNetworkConfig() const override;
		void OnInnerMessage(const std::string& serverId, std::uint32_t messageId, const std::vector<std::byte>& data) override;
		void OnInnerDisconnect(const std::string& serverId) override;
		void InitClientNetwork();
		void UninitClientNetwork();
		void HandlePrepareClientLogin(const std::string& serverId, const std::vector<std::byte>& data);
		bool ValidateClientHandshake(network::ClientNetworkSession::SessionId sessionId, const std::array<std::uint8_t, 32>& token);
		void CleanupClientAdmissions();
		void OnClientConnect(network::ClientNetworkSession::SessionId sessionId);
		void OnClientReceive(network::ClientNetworkSession::SessionId sessionId, std::uint32_t messageId, const std::vector<std::byte>& data);
		void OnClientDisconnect(network::ClientNetworkSession::SessionId sessionId);
		void HandleCreateAvatarRsp(const std::string& serverId, const std::vector<std::byte>& data);
		bool SendLoginRspToClient(network::ClientNetworkSession::SessionId sessionId, const std::vector<std::byte>& payload);
		void ConnectToGm();
		void StartHeartbeatTimer();
		void StopHeartbeatTimer();
		void OnHeartbeatTimer(TimerManager::TimerID timerId);
		void StartClientSessionTimeoutTimer();
		void StopClientSessionTimeoutTimer();
		void OnClientSessionTimeoutTimer(TimerManager::TimerID timerId);
		void UpdateClientSessionHeartbeat(network::ClientNetworkSession::SessionId sessionId);
		void DisconnectExpiredClientSessions();

		config::GateConfig config_;
		enum class AdmissionState
		{
			Reserved,
			Connected,
			LoggingIn,
			Established
		};
		struct ClientAdmission
		{
			std::string account;
			std::array<std::uint8_t, 32> token{};
			AdmissionState state = AdmissionState::Reserved;
			std::chrono::steady_clock::time_point deadline;
		};
		struct AdmissionRequest
		{
			network::PrepareClientLoginRspMessage response;
			std::chrono::steady_clock::time_point forgetAt;
		};
		std::unordered_map<network::ClientNetworkSession::SessionId, ClientAdmission> clientAdmissions_;
		std::unordered_map<std::string, AdmissionRequest> admissionRequests_;
		std::unique_ptr<network::ClientNetwork> clientNetwork_;
		std::optional<network::InnerNetwork::SessionId> gmSessionId_;
		std::optional<TimerManager::TimerID> heartbeatTimerId_;
		std::optional<TimerManager::TimerID> clientSessionTimeoutTimerId_;
		std::unordered_map<network::ClientNetworkSession::SessionId, std::chrono::steady_clock::time_point> clientSessionHeartbeats_;
		bool openGateReceived_ = false;
	};
}
