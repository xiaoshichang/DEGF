#include "server/gate/GateServer.h"

#include "core/Logger.h"
#include "network/client/ClientNetwork.h"
#include "core/ProcessPerformance.h"
#include "network/protocal/Message.h"
#include "network/protocal/MessageID.h"

#include <chrono>
#include <ctime>
#include <iomanip>
#include <sstream>

#ifdef _WIN32
#include <windows.h>
#include <bcrypt.h>
#else
#include <fstream>
#endif
#include <stdexcept>
#include <utility>

namespace de::server::engine
{
	namespace
	{
		constexpr auto kHeartBeatInterval = std::chrono::seconds(5);
		constexpr auto kClientHeartbeatTimeout = std::chrono::minutes(2);
		constexpr auto kClientHeartbeatCheckInterval = std::chrono::seconds(1);

		bool GenerateAdmissionToken(std::array<std::uint8_t, 32>& token)
		{
#ifdef _WIN32
			return BCryptGenRandom(nullptr, token.data(), static_cast<ULONG>(token.size()), BCRYPT_USE_SYSTEM_PREFERRED_RNG) == 0;
#else
			std::ifstream source("/dev/urandom", std::ios::binary);
			return static_cast<bool>(source.read(reinterpret_cast<char*>(token.data()), token.size()));
#endif
		}

		std::string EncodeAdmissionToken(const std::array<std::uint8_t, 32>& token)
		{
			constexpr char digits[] = "0123456789abcdef";
			std::string encoded;
			encoded.reserve(token.size() * 2);
			for (const auto value : token)
			{
				encoded.push_back(digits[value >> 4]);
				encoded.push_back(digits[value & 15]);
			}
			return encoded;
		}

		std::string FormatUtc(std::chrono::system_clock::time_point time)
		{
			const auto seconds = std::chrono::system_clock::to_time_t(time);
			std::tm utc{};
#ifdef _WIN32
			gmtime_s(&utc, &seconds);
#else
			gmtime_r(&seconds, &utc);
#endif
			std::ostringstream output;
			output << std::put_time(&utc, "%Y-%m-%dT%H:%M:%SZ");
			return output.str();
		}

		std::string BuildInnerNetworkEndpoint(const config::EndpointConfig& endpointConfig)
		{
			if (endpointConfig.host.empty() || endpointConfig.port == 0)
			{
				throw std::invalid_argument("Inner network endpoint is invalid.");
			}

			return "tcp://" + endpointConfig.host + ":" + std::to_string(endpointConfig.port);
		}

		config::GateConfig ResolveGateConfig(const config::ClusterConfig& clusterConfig, std::string_view serverId)
		{
			const auto* gateConfig = config::FindGateConfig(clusterConfig, serverId);
			if (gateConfig == nullptr)
			{
				throw std::invalid_argument("Gate config not found for server-id: " + std::string(serverId));
			}

			return *gateConfig;
		}
	}

	GateServer::GateServer(std::string serverId, std::string configPath, const config::ClusterConfig& clusterConfig)
		: ServerBase(serverId, std::move(configPath), clusterConfig)
		, config_(ResolveGateConfig(clusterConfig, serverId))
	{
	}

	GateServer::~GateServer()
	{
	}

	void GateServer::Init()
	{
		ServerBase::Init();
		auto* managedRuntimeService = GetManagedRuntimeService();
		if (managedRuntimeService != nullptr)
		{
			managedRuntimeService->SetCreateAvatarReqSender(
				[this](const std::string& targetServerId, const network::GuidBytes& avatarId, std::uint64_t clientSessionId)
				{
					network::CreateAvatarReqMessage message;
					message.avatarId = avatarId;
					message.clientSessionId = clientSessionId;
					return GetInnerNetwork().Send(
						targetServerId,
						static_cast<std::uint32_t>(network::MessageID::SS::CreateAvatarReq),
						message.Serialize()
					);
				}
			);
			managedRuntimeService->SetAvatarLoginRspSender(
				[this](std::uint64_t clientSessionId, const network::LoginRspMessage& message)
				{
					const auto iterator = clientAdmissions_.find(clientSessionId);
					if (iterator == clientAdmissions_.end()
						|| (message.isSuccess && iterator->second.state != AdmissionState::LoggingIn)
						|| (message.isSuccess && std::chrono::steady_clock::now() >= iterator->second.deadline)
						|| (!message.isSuccess && iterator->second.state != AdmissionState::LoggingIn
							&& iterator->second.state != AdmissionState::Established))
					{
						return false;
					}
					// Sending can synchronously disconnect and erase the admission record.
					if (message.isSuccess)
					{
						iterator->second.state = AdmissionState::Established;
					}
					const bool sent = SendLoginRspToClient(clientSessionId, message.Serialize());
					if (!message.isSuccess || !sent)
					{
						// Let managed takeover / response handling finish before disconnect dispatch reenters it.
						asio::post(GetIoContext(), [this, clientSessionId]()
						{
							if (clientNetwork_ != nullptr)
							{
								clientNetwork_->ActiveDisconnect(clientSessionId);
							}
						});
					}
					return sent;
				}
			);
			managedRuntimeService->SetActiveDisconnectClientSender(
				[this](std::uint64_t clientSessionId)
				{
					if (clientNetwork_ == nullptr)
					{
						return false;
					}

					return clientNetwork_->ActiveDisconnect(
						static_cast<network::ClientNetworkSession::SessionId>(clientSessionId)
					);
				}
			);
			managedRuntimeService->SetAvatarRpcToServerSender(
				[this](const std::string& targetServerId, const std::vector<std::byte>& payload)
				{
					return GetInnerNetwork().Send(
						targetServerId,
						static_cast<std::uint32_t>(network::MessageID::SS::AvatarRpcNtf),
						payload
					);
				}
			);
			managedRuntimeService->SetAvatarMovementToServerSender(
				[this](const std::string& targetServerId, const std::vector<std::byte>& payload)
				{
					return GetInnerNetwork().Send(
						targetServerId,
						static_cast<std::uint32_t>(network::MessageID::SS::AvatarMovementNtf),
						payload
					);
				}
			);
			managedRuntimeService->SetServerRpcToServerSender(
				[this](const std::string& targetServerId, const std::vector<std::byte>& payload)
				{
					return GetInnerNetwork().Send(
						targetServerId,
						static_cast<std::uint32_t>(network::MessageID::SS::ServerRpcNtf),
						payload
					);
				}
			);
			managedRuntimeService->SetSystemCommandToServerSender(
				[this](const std::string& targetServerId, const std::vector<std::byte>& payload)
				{
					return GetInnerNetwork().Send(
						targetServerId,
						static_cast<std::uint32_t>(network::MessageID::SS::SystemCommandNtf),
						payload
					);
				}
			);
			managedRuntimeService->SetAvatarRpcToClientSender(
				[this](std::uint64_t clientSessionId, const std::vector<std::byte>& payload)
				{
					if (clientNetwork_ == nullptr)
					{
						Logger::Warn("GateServer", "Cannot send avatar RPC because client network is not available.");
						return false;
					}

					return clientNetwork_->Send(
						static_cast<network::ClientNetworkSession::SessionId>(clientSessionId),
						static_cast<std::uint32_t>(network::MessageID::CS::RpcNtf),
						payload
					);
				}
			);
			managedRuntimeService->SetAvatarMovementToClientSender(
				[this](std::uint64_t clientSessionId, std::uint32_t messageId, const std::vector<std::byte>& payload)
				{
					if (clientNetwork_ == nullptr)
					{
						Logger::Warn("GateServer", "Cannot send avatar movement because client network is not available.");
						return false;
					}

					return clientNetwork_->Send(
						static_cast<network::ClientNetworkSession::SessionId>(clientSessionId),
						messageId,
						payload
					);
				}
			);
		}

		ConnectToGm();
		StartHeartbeatTimer();
		Logger::Info("GateServer", "Init");
	}

	void GateServer::Uninit()
	{
		Logger::Info("GateServer", "Uninit");
		StopHeartbeatTimer();
		StopClientSessionTimeoutTimer();
		gmSessionId_.reset();
		openGateReceived_ = false;
		UninitClientNetwork();
		clientSessionHeartbeats_.clear();

		auto* managedRuntimeService = GetManagedRuntimeService();
		if (managedRuntimeService != nullptr)
		{
			managedRuntimeService->SetCreateAvatarReqSender({});
			managedRuntimeService->SetAvatarLoginRspSender({});
			managedRuntimeService->SetActiveDisconnectClientSender({});
			managedRuntimeService->SetAvatarRpcToServerSender({});
			managedRuntimeService->SetAvatarMovementToServerSender({});
			managedRuntimeService->SetAvatarRpcToClientSender({});
			managedRuntimeService->SetAvatarMovementToClientSender({});
			managedRuntimeService->SetServerRpcToServerSender({});
			managedRuntimeService->SetSystemCommandToServerSender({});
		}

		ServerBase::Uninit();
	}

	const config::TelnetConfig& GateServer::GetTelnetConfig() const
	{
		return config_.telnet;
	}

	const config::NetworkConfig& GateServer::GetInnerNetworkConfig() const
	{
		return config_.innerNetwork;
	}

	void GateServer::OnInnerDisconnect(const std::string& serverId)
	{
		if (config::IsGmServerId(serverId))
		{
			gmSessionId_.reset();
			openGateReceived_ = false;
			UninitClientNetwork();
			clientSessionHeartbeats_.clear();
		}

		ServerBase::OnInnerDisconnect(serverId);
	}

	void GateServer::OnInnerMessage(const std::string& serverId, std::uint32_t messageId, const std::vector<std::byte>& data)
	{
		switch (static_cast<network::MessageID::SS>(messageId))
		{
		case network::MessageID::SS::OpenGateNtf:
			if (serverId != config::GetCanonicalGmServerId() || !GetInnerNetwork().HasRegisteredSession(serverId) || !data.empty())
			{
				Logger::Warn("GateServer", "Rejected OpenGateNtf from an invalid sender or with an invalid payload.");
				return;
			}
			InitClientNetwork();
			if (clientNetwork_ != nullptr && clientNetwork_->IsListening())
			{
				openGateReceived_ = true;
				GetInnerNetwork().Send(serverId, static_cast<std::uint32_t>(network::MessageID::SS::GateClientReadyNtf), {});
				Logger::Info("GateServer", "Client network listening; sent GateClientReadyNtf.");
			}
			return;

		case network::MessageID::SS::PrepareClientLoginReq:
			HandlePrepareClientLogin(serverId, data);
			return;

		case network::MessageID::SS::CreateAvatarRsp:
			HandleCreateAvatarRsp(serverId, data);
			return;

		case network::MessageID::SS::StubDistributeNtf:
		{
			auto* managedRuntimeService = GetManagedRuntimeService();
			if (managedRuntimeService == nullptr || !managedRuntimeService->HandleStubDistribute(data))
			{
				Logger::Warn("GateServer", "Failed to process StubDistributeNtf payload in managed runtime.");
				return;
			}

			if (!GetInnerNetwork().Send(serverId, static_cast<std::uint32_t>(network::MessageID::SS::StubDistributeGateAck), {}))
			{
				Logger::Warn("GateServer", "Failed to send StubDistributeGateAck to " + serverId + ".");
				return;
			}

			Logger::Info("GateServer", "Sent StubDistributeGateAck to " + serverId + ".");
			return;
		}

		case network::MessageID::SS::AvatarRpcNtf:
			if (auto* managedRuntimeService = GetManagedRuntimeService();
				managedRuntimeService == nullptr || !managedRuntimeService->HandleServerAvatarRpc(serverId, data))
			{
				Logger::Warn("GateServer", "Failed to handle AvatarRpcNtf in managed runtime.");
			}
			return;

		case network::MessageID::SS::AvatarMovementNtf:
			if (auto* managedRuntimeService = GetManagedRuntimeService();
				managedRuntimeService == nullptr || !managedRuntimeService->HandleServerAvatarMovement(serverId, data))
			{
				Logger::Warn("GateServer", "Failed to handle AvatarMovementNtf in managed runtime.");
			}
			return;

		case network::MessageID::SS::ServerRpcNtf:
			if (auto* managedRuntimeService = GetManagedRuntimeService();
				managedRuntimeService == nullptr || !managedRuntimeService->HandleServerRpc(serverId, data))
			{
				Logger::Warn("GateServer", "Failed to handle ServerRpcNtf in managed runtime.");
			}
			return;

		case network::MessageID::SS::SystemCommandNtf:
			if (auto* managedRuntimeService = GetManagedRuntimeService();
				managedRuntimeService == nullptr || !managedRuntimeService->HandleSystemCommand(serverId, data))
			{
				Logger::Warn("GateServer", "Failed to handle SystemCommandNtf in managed runtime.");
			}
			return;

		default:
			ServerBase::OnInnerMessage(serverId, messageId, data);
			return;
		}
	}

	void GateServer::InitClientNetwork()
	{
		if (clientNetwork_ != nullptr)
		{
			return;
		}

		clientNetwork_ = std::make_unique<network::ClientNetwork>(
			GetIoContext(),
			GetClusterConfig().kcp,
			network::ClientNetworkCallbacks{
				[this](network::ClientNetworkSession::SessionId sessionId)
				{
					OnClientConnect(sessionId);
				},
				[this](network::ClientNetworkSession::SessionId sessionId, std::uint32_t messageId, const std::vector<std::byte>& data)
				{
					OnClientReceive(sessionId, messageId, data);
				},
				[this](network::ClientNetworkSession::SessionId sessionId)
				{
					OnClientDisconnect(sessionId);
				},
				[this](network::ClientNetworkSession::SessionId sessionId, const std::array<std::uint8_t, 32>& token)
				{
					return ValidateClientHandshake(sessionId, token);
				}
			}
		);

		if (!clientNetwork_->Listen(config::NetworkConfig{ config_.clientNetwork.listenEndpoint }))
		{
			clientNetwork_.reset();
			Logger::Error("GateServer", "Failed to start client network.");
			return;
		}

		StartClientSessionTimeoutTimer();
	}

	void GateServer::UninitClientNetwork()
	{
		StopClientSessionTimeoutTimer();
		clientSessionHeartbeats_.clear();
		clientNetwork_.reset();
		clientAdmissions_.clear();
		admissionRequests_.clear();
	}

	void GateServer::OnClientConnect(network::ClientNetworkSession::SessionId sessionId)
	{
		UpdateClientSessionHeartbeat(sessionId);
		Logger::Info("GateServer", "Client session connected: " + std::to_string(sessionId));
	}

	void GateServer::HandlePrepareClientLogin(const std::string& serverId, const std::vector<std::byte>& data)
	{
		if (serverId != config::GetCanonicalLoginServerId() || !GetInnerNetwork().HasRegisteredSession(serverId))
		{
			Logger::Warn("GateServer", "Rejected client admission from an unregistered Login sender.");
			return;
		}
		network::PrepareClientLoginReqMessage request;
		if (!network::PrepareClientLoginReqMessage::TryDeserialize(data, request))
		{
			Logger::Warn("GateServer", "Rejected invalid PrepareClientLoginReq.");
			return;
		}
		CleanupClientAdmissions();
		network::PrepareClientLoginRspMessage response;
		response.requestID = request.requestID;
		response.account = request.account;
		response.code = "gate_unavailable";
		response.error = "Gate client network is not open";
		const auto sendResponse = [this, &serverId](const network::PrepareClientLoginRspMessage& result)
		{
			return GetInnerNetwork().Send(serverId, static_cast<std::uint32_t>(network::MessageID::SS::PrepareClientLoginRsp), result.Serialize());
		};
		if (!openGateReceived_ || clientNetwork_ == nullptr || !clientNetwork_->IsListening())
		{
			sendResponse(response);
			return;
		}
		const auto now = std::chrono::steady_clock::now();
		const auto key = request.account + '\0' + request.requestID;
		auto* managedRuntimeService = GetManagedRuntimeService();
		const int loginAllowed = managedRuntimeService == nullptr ? -1 : managedRuntimeService->CheckClientLoginAllowed(request.account);
		if (loginAllowed != 0)
		{
			response.statusCode = loginAllowed == 1 ? 409 : 503;
			response.code = loginAllowed == 1 ? "logout_in_progress" : "gate_unavailable";
			response.error = loginAllowed == 1 ? "Account logout is in progress" : "Gate managed runtime is unavailable";
			sendResponse(response);
			return;
		}
		const auto existing = admissionRequests_.find(key);
		if (existing != admissionRequests_.end())
		{
			const auto admission = clientAdmissions_.find(existing->second.response.sessionId);
			if (admission != clientAdmissions_.end() && admission->second.state == AdmissionState::Reserved
				&& now < admission->second.deadline)
			{
				sendResponse(existing->second.response);
				return;
			}
			response.statusCode = 409;
			response.code = "admission_consumed_or_expired";
			response.error = "Admission request has already been consumed or expired";
			sendResponse(response);
			return;
		}
		const auto& settings = GetClusterConfig().clientAdmission;
		const auto capacity = static_cast<std::size_t>(settings.maxPendingPerGate);
		std::size_t pendingCount = 0;
		for (const auto& [sessionId, admission] : clientAdmissions_)
		{
			(void)sessionId;
			if (admission.state != AdmissionState::Established)
			{
				++pendingCount;
			}
		}
		// Tombstones are also bounded and remain for another reservation lifetime after expiry.
		if (pendingCount >= capacity || admissionRequests_.size() >= capacity * 2)
		{
			response.code = "gate_admission_full";
			response.error = "Gate pending admission capacity is exhausted";
			sendResponse(response);
			return;
		}
		ClientAdmission admission;
		admission.account = request.account;
		if (!GenerateAdmissionToken(admission.token))
		{
			response.code = "admission_random_unavailable";
			response.error = "Secure admission token generation failed";
			sendResponse(response);
			return;
		}
		const auto allocation = clientNetwork_->AllocateSession();
		if (!allocation.has_value())
		{
			response.code = "admission_allocation_failed";
			response.error = "Client session allocation failed";
			sendResponse(response);
			return;
		}
		const auto lifetime = std::chrono::milliseconds(settings.reservationTtlMs);
		admission.deadline = now + lifetime;
		response.success = true;
		response.statusCode = 200;
		response.code = "ok";
		response.error.clear();
		response.sessionId = allocation->sessionId;
		response.conv = allocation->conv;
		response.admissionToken = EncodeAdmissionToken(admission.token);
		response.expiresAtUtc = FormatUtc(std::chrono::system_clock::now() + lifetime);
		clientAdmissions_.emplace(allocation->sessionId, std::move(admission));
		admissionRequests_.emplace(key, AdmissionRequest{ response, now + lifetime * 2 });
		sendResponse(response);
	}

	bool GateServer::ValidateClientHandshake(network::ClientNetworkSession::SessionId sessionId, const std::array<std::uint8_t, 32>& token)
	{
		const auto iterator = clientAdmissions_.find(sessionId);
		if (iterator == clientAdmissions_.end() || iterator->second.state != AdmissionState::Reserved
			|| std::chrono::steady_clock::now() >= iterator->second.deadline)
		{
			return false;
		}
		std::uint8_t difference = 0;
		for (std::size_t index = 0; index < token.size(); ++index)
		{
			difference |= iterator->second.token[index] ^ token[index];
		}
		if (difference != 0)
		{
			return false;
		}
		iterator->second.token.fill(0);
		iterator->second.state = AdmissionState::Connected;
		iterator->second.deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(GetClusterConfig().clientAdmission.loginTimeoutMs);
		return true;
	}

	void GateServer::CleanupClientAdmissions()
	{
		const auto now = std::chrono::steady_clock::now();
		std::vector<network::ClientNetworkSession::SessionId> expired;
		for (const auto& [sessionId, admission] : clientAdmissions_)
		{
			if (admission.state != AdmissionState::Established && now >= admission.deadline)
			{
				expired.push_back(sessionId);
			}
		}
		for (const auto sessionId : expired)
		{
			if (clientNetwork_ != nullptr)
			{
				clientNetwork_->ActiveDisconnect(sessionId);
			}
			clientAdmissions_.erase(sessionId);
		}
		for (auto iterator = admissionRequests_.begin(); iterator != admissionRequests_.end();)
		{
			if (now >= iterator->second.forgetAt)
			{
				iterator = admissionRequests_.erase(iterator);
			}
			else
			{
				++iterator;
			}
		}
	}

	void GateServer::OnClientReceive(network::ClientNetworkSession::SessionId sessionId, std::uint32_t messageId, const std::vector<std::byte>& data)
	{
		if (messageId == static_cast<std::uint32_t>(network::MessageID::CS::HeartBeatNtf))
		{
			if (!data.empty())
			{
				Logger::Warn("GateServer", "Received invalid client HeartBeatNtf payload.");
				return;
			}

			UpdateClientSessionHeartbeat(sessionId);
			return;
		}

		const auto admissionIterator = clientAdmissions_.find(sessionId);
		if (admissionIterator == clientAdmissions_.end())
		{
			clientNetwork_->ActiveDisconnect(sessionId);
			return;
		}
		if (messageId != static_cast<std::uint32_t>(network::MessageID::CS::LoginReq)
			&& admissionIterator->second.state != AdmissionState::Established)
		{
			clientNetwork_->ActiveDisconnect(sessionId);
			return;
		}

		if (messageId == static_cast<std::uint32_t>(network::MessageID::CS::LogoutReq))
		{
			auto* managedRuntimeService = GetManagedRuntimeService();
			if (managedRuntimeService == nullptr || !managedRuntimeService->HandleClientLogout(sessionId, data))
			{
				Logger::Warn("GateServer", "Failed to handle client logout in managed runtime.");
			}

			return;
		}

		if (messageId == static_cast<std::uint32_t>(network::MessageID::CS::RpcNtf))
		{
			auto* managedRuntimeService = GetManagedRuntimeService();
			if (managedRuntimeService == nullptr || !managedRuntimeService->HandleClientAvatarRpc(sessionId, data))
			{
				Logger::Warn("GateServer", "Failed to handle client avatar RPC in managed runtime.");
			}

			return;
		}

		if (messageId == static_cast<std::uint32_t>(network::MessageID::CS::AvatarMovementReportNtf))
		{
			auto* managedRuntimeService = GetManagedRuntimeService();
			if (managedRuntimeService == nullptr || !managedRuntimeService->HandleClientAvatarMovement(sessionId, data))
			{
				Logger::Warn("GateServer", "Failed to handle client avatar movement in managed runtime.");
			}

			return;
		}

		if (messageId != static_cast<std::uint32_t>(network::MessageID::CS::LoginReq))
		{
			Logger::Warn("GateServer", "Unhandled client messageId=" + std::to_string(messageId) + ".");
			return;
		}

		auto* managedRuntimeService = GetManagedRuntimeService();
		if (managedRuntimeService == nullptr)
		{
			Logger::Warn("GateServer", "Managed runtime is not available for client message.");
			clientNetwork_->ActiveDisconnect(sessionId);
			return;
		}

		network::LoginReqMessage loginReq;
		if (!network::LoginReqMessage::TryDeserialize(data.data(), data.size(), loginReq))
		{
			Logger::Warn("GateServer", "Received invalid LoginReq payload.");
			clientNetwork_->ActiveDisconnect(sessionId);
			return;
		}

		if (admissionIterator->second.state != AdmissionState::Connected
			|| std::chrono::steady_clock::now() >= admissionIterator->second.deadline)
		{
			clientNetwork_->ActiveDisconnect(sessionId);
			return;
		}
		const auto account = admissionIterator->second.account;
		admissionIterator->second.state = AdmissionState::LoggingIn;
		if (!managedRuntimeService->HandleAvatarLoginReq(sessionId, account))
		{
			Logger::Warn("GateServer", "Failed to handle AvatarLoginReq in managed runtime.");
			clientNetwork_->ActiveDisconnect(sessionId);
			return;
		}
	}

	void GateServer::OnClientDisconnect(network::ClientNetworkSession::SessionId sessionId)
	{
		clientSessionHeartbeats_.erase(sessionId);
		clientAdmissions_.erase(sessionId);
		Logger::Info("GateServer", "Client session disconnected: " + std::to_string(sessionId));
		auto* managedRuntimeService = GetManagedRuntimeService();
		if (managedRuntimeService == nullptr)
		{
			return;
		}

		if (!managedRuntimeService->HandleClientDisconnect(sessionId))
		{
			Logger::Warn("GateServer", "Failed to handle client disconnect in managed runtime.");
		}
	}

	void GateServer::StartClientSessionTimeoutTimer()
	{
		if (clientSessionTimeoutTimerId_.has_value())
		{
			return;
		}

		clientSessionTimeoutTimerId_ = GetTimerManager().AddTimer(
			std::chrono::duration_cast<std::chrono::milliseconds>(kClientHeartbeatCheckInterval),
			[this](TimerManager::TimerID timerId)
			{
				OnClientSessionTimeoutTimer(timerId);
			},
			true
		);
	}

	void GateServer::StopClientSessionTimeoutTimer()
	{
		if (!clientSessionTimeoutTimerId_.has_value())
		{
			return;
		}

		GetTimerManager().CancelTimer(*clientSessionTimeoutTimerId_);
		clientSessionTimeoutTimerId_.reset();
	}

	void GateServer::OnClientSessionTimeoutTimer(TimerManager::TimerID timerId)
	{
		if (!clientSessionTimeoutTimerId_.has_value() || *clientSessionTimeoutTimerId_ != timerId)
		{
			return;
		}

		CleanupClientAdmissions();
		DisconnectExpiredClientSessions();
	}

	void GateServer::UpdateClientSessionHeartbeat(network::ClientNetworkSession::SessionId sessionId)
	{
		clientSessionHeartbeats_[sessionId] = std::chrono::steady_clock::now();
	}

	void GateServer::DisconnectExpiredClientSessions()
	{
		if (clientNetwork_ == nullptr)
		{
			return;
		}

		const auto now = std::chrono::steady_clock::now();
		std::vector<network::ClientNetworkSession::SessionId> expiredSessionIds;
		for (const auto& [sessionId, lastHeartbeat] : clientSessionHeartbeats_)
		{
			if (now - lastHeartbeat >= kClientHeartbeatTimeout)
			{
				expiredSessionIds.push_back(sessionId);
			}
		}

		for (const auto sessionId : expiredSessionIds)
		{
			Logger::Warn("GateServer", "Client session heartbeat timeout, disconnecting sessionId=" + std::to_string(sessionId) + ".");
			clientNetwork_->ActiveDisconnect(sessionId);
		}
	}

	void GateServer::HandleCreateAvatarRsp(const std::string& serverId, const std::vector<std::byte>& data)
	{
		auto* managedRuntimeService = GetManagedRuntimeService();
		if (managedRuntimeService == nullptr)
		{
			Logger::Warn("GateServer", "Managed runtime is not available for CreateAvatarRsp.");
			return;
		}

		network::CreateAvatarRspMessage createAvatarRsp;
		if (!network::CreateAvatarRspMessage::TryDeserialize(data.data(), data.size(), createAvatarRsp))
		{
			Logger::Warn("GateServer", "Received invalid CreateAvatarRsp payload.");
			return;
		}

		if (!managedRuntimeService->HandleCreateAvatarRsp(
			serverId,
			createAvatarRsp.avatarId,
			createAvatarRsp.clientSessionId,
			createAvatarRsp.isSuccess,
			createAvatarRsp.statusCode,
			createAvatarRsp.error,
			createAvatarRsp.avatarData
		))
		{
			Logger::Warn("GateServer", "Failed to handle CreateAvatarRsp in managed runtime.");
			return;
		}
	}

	bool GateServer::SendLoginRspToClient(network::ClientNetworkSession::SessionId sessionId, const std::vector<std::byte>& payload)
	{
		if (clientNetwork_ == nullptr)
		{
			Logger::Warn("GateServer", "Cannot send LoginRsp because client network is not available.");
			return false;
		}

		if (!clientNetwork_->Send(sessionId, static_cast<std::uint32_t>(network::MessageID::CS::LoginRsp), payload))
		{
			Logger::Warn("GateServer", "Failed to send LoginRsp to client session " + std::to_string(sessionId) + ".");
			return false;
		}

		return true;
	}

	void GateServer::ConnectToGm()
	{
		if (gmSessionId_.has_value())
		{
			return;
		}

		const auto gmEndpoint = BuildInnerNetworkEndpoint(GetClusterConfig().gm.innerNetwork.listenEndpoint);
		auto* session = GetInnerNetwork().ConnectTo(gmEndpoint);
		if (session == nullptr)
		{
			Logger::Warn("GateServer", "Failed to connect inner network to GM: " + gmEndpoint);
			return;
		}

		gmSessionId_ = session->GetSessionId();
		Logger::Info("GateServer", "Connecting inner network to GM at " + gmEndpoint);
	}

	void GateServer::StartHeartbeatTimer()
	{
		if (heartbeatTimerId_.has_value())
		{
			return;
		}

		heartbeatTimerId_ = GetTimerManager().AddTimer(
			std::chrono::duration_cast<std::chrono::milliseconds>(kHeartBeatInterval),
			[this](TimerManager::TimerID timerId)
			{
				OnHeartbeatTimer(timerId);
			},
			true
		);
	}

	void GateServer::StopHeartbeatTimer()
	{
		if (!heartbeatTimerId_.has_value())
		{
			return;
		}

		GetTimerManager().CancelTimer(*heartbeatTimerId_);
		heartbeatTimerId_.reset();
	}

	void GateServer::OnHeartbeatTimer(TimerManager::TimerID timerId)
	{
		if (!heartbeatTimerId_.has_value() || *heartbeatTimerId_ != timerId)
		{
			return;
		}

		auto& innerNetwork = GetInnerNetwork();
		const std::string gmServerId(config::GetCanonicalGmServerId());
		if (!innerNetwork.HasRegisteredSession(gmServerId))
		{
			Logger::Warn("Gate", "OnHeartbeatTimer gm not registered.");
			return;
		}

		if (!innerNetwork.Send(
			gmServerId,
			static_cast<std::uint32_t>(network::MessageID::SS::HeartBeatWithDataNtf),
			[&]()
			{
				const network::HeartBeatWithDataNtfMessage heartBeatMessage
				{
					network::HeartBeatWithDataNtfMessage::kCurrentVersion,
					0,
					CollectProcessPerformanceSnapshot()
				};
				const auto bytes = heartBeatMessage.Serialize();
				std::vector<std::byte> payload(bytes.size());
				for (std::size_t index = 0; index < bytes.size(); ++index)
				{
					payload[index] = static_cast<std::byte>(bytes[index]);
				}
				return payload;
			}()
		))
		{
			Logger::Warn("GateServer", "Failed to send heartbeat to GM.");
		}
	}
}
