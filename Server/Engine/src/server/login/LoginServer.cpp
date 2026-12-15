#include "server/login/LoginServer.h"

#include "core/Logger.h"
#include "network/protocal/Message.h"
#include "network/protocal/MessageID.h"

#include <stdexcept>
#include <utility>

namespace de::server::engine
{
	LoginServer::LoginServer(std::string serverId, std::string configPath, const config::ClusterConfig& clusterConfig)
		: ServerBase(std::move(serverId), std::move(configPath), clusterConfig)
		, config_(clusterConfig.login)
	{
	}

	LoginServer::~LoginServer() = default;

	void LoginServer::Init()
	{
		// Prepare authentication, internal links and the HTTP listener; GM grants public login separately.
		ServerBase::Init();
		httpService_ = std::make_unique<HttpService>(GetIoContext(), GetServerId(),
			[this](const HttpRequest& request, HttpService::ResponseCallback callback)
			{
				HandleHttpRequest(request, std::move(callback));
			});
		httpService_->Start(config_.http);
		if (!httpService_->IsRunning())
		{
			throw std::runtime_error("Login HTTP listener failed to start.");
		}
		ConnectToCluster();
		maintenanceTimerId_ = GetTimerManager().AddTimer(std::chrono::milliseconds(250),
			[this](TimerManager::TimerID timerId) { OnMaintenanceTimer(timerId); }, true);
		Logger::Info("LoginServer", "Initialized; waiting for cluster login permission.");
	}

	void LoginServer::Uninit()
	{
		// Stop accepting logins and release callbacks before shutting down the managed runtime and network.
		onlineSample_.reset();
		loginOpen_ = false;
		openLoginGranted_ = false;
		if (maintenanceTimerId_)
		{
			GetTimerManager().CancelTimer(*maintenanceTimerId_);
			maintenanceTimerId_.reset();
		}
		while (!pendingRequests_.empty())
		{
			const auto request = pendingRequests_.begin()->second;
			FailRequest(request, 503, "LoginUnavailable", "login server is stopping");
		}
		if (httpService_)
		{
			httpService_->Stop();
			httpService_.reset();
		}
		readyNotified_ = false;
		ServerBase::Uninit();
	}

	const config::TelnetConfig& LoginServer::GetTelnetConfig() const
	{
		return config_.telnet;
	}

	const config::NetworkConfig& LoginServer::GetInnerNetworkConfig() const
	{
		return config_.innerNetwork;
	}

	void LoginServer::ConnectToCluster()
	{
		auto connect = [this](const config::EndpointConfig& endpoint)
		{
			GetInnerNetwork().ConnectTo("tcp://" + endpoint.host + ":" + std::to_string(endpoint.port));
		};
		connect(GetClusterConfig().gm.innerNetwork.listenEndpoint);
		for (const auto& [serverId, gate] : GetClusterConfig().gate)
		{
			(void)serverId;
			connect(gate.innerNetwork.listenEndpoint);
		}
	}

	bool LoginServer::AreAllGateSessionsRegistered()
	{
		const auto& network = GetInnerNetwork();
		for (const auto& [serverId, gate] : GetClusterConfig().gate)
		{
			(void)gate;
			if (!network.HasRegisteredSession(serverId))
			{
				return false;
			}
		}
		return true;
	}

	void LoginServer::OnInnerRegistered(const std::string& serverId)
	{
		ServerBase::OnInnerRegistered(serverId);
		TryNotifyReady();
		TryOpenLogin();
	}

	void LoginServer::TryNotifyReady()
	{
		if (readyNotified_ || !httpService_ || !httpService_->IsRunning() || !AreAllGateSessionsRegistered())
		{
			return;
		}
		const std::string gm(config::GetCanonicalGmServerId());
		if (GetInnerNetwork().HasRegisteredSession(gm)
			&& GetInnerNetwork().Send(gm, static_cast<std::uint32_t>(network::MessageID::SS::LoginReadyNtf), {}))
		{
			readyNotified_ = true;
			Logger::Info("LoginServer", "Authentication and all Gate links ready; sent LoginReadyNtf.");
		}
	}

	void LoginServer::OnInnerDisconnect(const std::string& serverId)
	{
		if (config::IsGmServerId(serverId))
		{
			loginOpen_ = false;
			openLoginGranted_ = false;
			readyNotified_ = false;
		}
		if (onlineSample_ && onlineSample_->pendingGates.count(serverId))
		{
			FinishPerformanceSample();
		}
		std::vector<std::shared_ptr<PendingLogin>> failed;
		for (const auto& [requestID, request] : pendingRequests_)
		{
			(void)requestID;
			if (config::IsGmServerId(serverId) || request->gateServerId == serverId)
			{
				failed.push_back(request);
			}
		}
		for (const auto& request : failed)
		{
			FailRequest(request, 503, "GateUnavailable", "target Gate connection is unavailable");
		}
		ServerBase::OnInnerDisconnect(serverId);
	}

	void LoginServer::OnPerformanceSample(const ProcessPerformanceSnapshot& snapshot)
	{
		FinishPerformanceSample();
		if (!AreAllGateSessionsRegistered() || !GetInnerNetwork().HasRegisteredSession(std::string(config::GetCanonicalGmServerId())))
		{
			ServerBase::OnPerformanceSample(snapshot);
			return;
		}

		// An account is permanently assigned to one Gate. Only combine replies from this sample.
		auto& sample = onlineSample_.emplace();
		sample.snapshot = snapshot;
		sample.deadline = std::chrono::steady_clock::now() + std::chrono::seconds(1);
		for (const auto& entry : GetClusterConfig().gate)
		{
			sample.pendingGates.insert(entry.first);
		}
		const auto request = network::GateOnlineCountMessage{ snapshot.timestampMs, std::nullopt }.Serialize();
		for (const auto& entry : GetClusterConfig().gate)
		{
			if (!GetInnerNetwork().Send(entry.first, static_cast<std::uint32_t>(network::MessageID::SS::GateOnlineCountReq), request))
			{
				FinishPerformanceSample();
				return;
			}
		}
	}

	void LoginServer::FinishPerformanceSample()
	{
		if (!onlineSample_)
		{
			return;
		}
		auto snapshot = onlineSample_->snapshot;
		if (onlineSample_->pendingGates.empty() && onlineSample_->total < network::HeartBeatWithDataNtfMessage::kCountUnavailable)
		{
			snapshot.onlineCount = static_cast<std::uint32_t>(onlineSample_->total);
		}
		onlineSample_.reset();
		ServerBase::OnPerformanceSample(snapshot);
	}

	void LoginServer::OnInnerMessage(const std::string& serverId, std::uint32_t messageId, const std::vector<std::byte>& data)
	{
		if (messageId == static_cast<std::uint32_t>(network::MessageID::SS::GateOnlineCountRsp))
		{
			network::GateOnlineCountMessage response;
			if (!onlineSample_ || !network::GateOnlineCountMessage::TryDeserialize(data, response) || !response.count
				|| response.sampleId != onlineSample_->snapshot.timestampMs || !onlineSample_->pendingGates.erase(serverId))
			{
				return;
			}
			onlineSample_->total += *response.count;
			if (onlineSample_->pendingGates.empty())
			{
				FinishPerformanceSample();
			}
			return;
		}
		if (messageId == static_cast<std::uint32_t>(network::MessageID::SS::OpenLoginNtf))
		{
			if (!config::IsGmServerId(serverId) || !data.empty())
			{
				return;
			}
			// Remember permission even if a Gate link briefly disappears before this message is dispatched.
			openLoginGranted_ = true;
			TryOpenLogin();
			return;
		}
		if (messageId == static_cast<std::uint32_t>(network::MessageID::SS::PrepareClientLoginRsp))
		{
			HandlePrepareResponse(serverId, data);
			return;
		}
		ServerBase::OnInnerMessage(serverId, messageId, data);
	}

	void LoginServer::TryOpenLogin()
	{
		if (!openLoginGranted_ || !readyNotified_ || !AreAllGateSessionsRegistered())
		{
			return;
		}
		if (!loginOpen_)
		{
			loginOpen_ = true;
			Logger::Info("LoginServer", "Public login opened by GM.");
		}
		GetInnerNetwork().Send(std::string(config::GetCanonicalGmServerId()),
			static_cast<std::uint32_t>(network::MessageID::SS::LoginOpenedNtf), {});
	}

	void LoginServer::OnMaintenanceTimer(TimerManager::TimerID timerId)
	{
		if (!maintenanceTimerId_ || *maintenanceTimerId_ != timerId)
		{
			return;
		}
		const auto now = std::chrono::steady_clock::now();
		if (onlineSample_ && onlineSample_->deadline <= now)
		{
			FinishPerformanceSample();
		}
		std::vector<std::shared_ptr<PendingLogin>> expired;
		for (const auto& [requestID, request] : pendingRequests_)
		{
			(void)requestID;
			if (request->deadline <= now)
			{
				expired.push_back(request);
			}
		}
		for (const auto& request : expired)
		{
			FailRequest(request, 504, "LoginTimeout", "login request timed out; account Gate assignment is retained");
		}
		TryNotifyReady();
	}
}
