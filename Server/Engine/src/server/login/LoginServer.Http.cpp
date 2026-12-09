#include "server/login/LoginServer.h"

#include "core/Logger.h"
#include "network/protocal/LoginAdmission.h"
#include "network/protocal/MessageID.h"

#include <boost/json.hpp>
#include <boost/uuid/string_generator.hpp>
#include <boost/uuid/uuid_io.hpp>

#include <algorithm>
#include <cctype>
#include <utility>

namespace de::server::engine
{
	namespace
	{
		std::string TrimAccount(const std::string& value)
		{
			const auto begin = std::find_if_not(value.begin(), value.end(),
				[](unsigned char character) { return std::isspace(character) != 0; });
			const auto end = std::find_if_not(value.rbegin(), value.rend(),
				[](unsigned char character) { return std::isspace(character) != 0; }).base();
			return begin < end ? std::string(begin, end) : std::string{};
		}

		bool TryNormalizeRequestID(const std::string& value, std::string& result)
		{
			if (value.size() != 36 || value[8] != '-' || value[13] != '-' || value[18] != '-' || value[23] != '-')
			{
				return false;
			}
			try
			{
				const auto uuid = boost::uuids::string_generator{}(value);
				if (uuid.is_nil())
				{
					return false;
				}
				result = boost::uuids::to_string(uuid);
				return true;
			}
			catch (const std::runtime_error&)
			{
				return false;
			}
		}
	}

	HttpResponse LoginServer::BuildFailure(int statusCode, const std::string& code,
		const std::string& error, const std::string& requestID)
	{
		std::string statusText = "Service Unavailable";
		switch (statusCode)
		{
		case 400: statusText = "Bad Request"; break;
		case 401: statusText = "Unauthorized"; break;
		case 403: statusText = "Forbidden"; break;
		case 404: statusText = "Not Found"; break;
		case 405: statusText = "Method Not Allowed"; break;
		case 409: statusText = "Conflict"; break;
		case 429: statusText = "Too Many Requests"; break;
		case 504: statusText = "Gateway Timeout"; break;
		default: break;
		}
		return HttpResponse{statusCode, std::move(statusText), "application/json; charset=utf-8",
			boost::json::serialize(boost::json::object{
				{ "version", 1 }, { "requestID", requestID }, { "code", code }, { "error", error }
			})};
	}

	void LoginServer::HandleHttpRequest(const HttpRequest& request, HttpService::ResponseCallback callback)
	{
		if (request.target != "/api/auth" && request.target != "/auth")
		{
			callback(BuildFailure(404, "NotFound", "not found", ""));
			return;
		}
		if (request.method != "POST")
		{
			callback(BuildFailure(405, "MethodNotAllowed", "POST is required", ""));
			return;
		}
		boost::json::error_code parseError;
		const auto parsed = boost::json::parse(request.body, parseError);
		if (parseError || !parsed.is_object())
		{
			callback(BuildFailure(400, "InvalidRequest", "invalid JSON request", ""));
			return;
		}
		const auto& object = parsed.as_object();
		const auto* version = object.if_contains("version");
		const auto* requestIDValue = object.if_contains("requestID");
		const auto* accountValue = object.if_contains("account");
		const auto* passwordValue = object.if_contains("password");
		std::string requestID;
		if (version == nullptr || !version->is_int64() || version->as_int64() != 1
			|| requestIDValue == nullptr || !requestIDValue->is_string()
			|| !TryNormalizeRequestID(boost::json::value_to<std::string>(*requestIDValue), requestID)
			|| accountValue == nullptr || !accountValue->is_string() || passwordValue == nullptr || !passwordValue->is_string())
		{
			callback(BuildFailure(400, "InvalidRequest", "version, nonempty GUID requestID, account and password are required", requestID));
			return;
		}
		if (!loginOpen_)
		{
			callback(BuildFailure(503, "LoginNotReady", "login is not open", requestID));
			return;
		}
		const auto account = TrimAccount(boost::json::value_to<std::string>(*accountValue));
		const auto password = boost::json::value_to<std::string>(*passwordValue);
		if (account.empty() || account.size() > 1024 || password.size() > 4096 || account.find('\0') != std::string::npos)
		{
			callback(BuildFailure(400, "InvalidRequest", "invalid account or password length", requestID));
			return;
		}
		if (const auto found = pendingRequests_.find(requestID); found != pendingRequests_.end())
		{
			if (requestHistory_.at(requestID).account != account)
			{
				callback(BuildFailure(409, "RequestIDConflict", "requestID belongs to another account", requestID));
			}
			else
			{
				callback(BuildFailure(409, "LoginInProgress", "this request is already being processed", requestID));
			}
			return;
		}
		if (pendingAccounts_.count(account) != 0)
		{
			callback(BuildFailure(409, "LoginInProgress", "another login for this account is in progress", requestID));
			return;
		}
		const auto now = std::chrono::steady_clock::now();
		const auto history = requestHistory_.find(requestID);
		if (history != requestHistory_.end())
		{
			if (history->second.account != account || now >= history->second.retryUntil)
			{
				callback(BuildFailure(409, "RequestExpiredOrReused", "start a new login with a fresh RequestID", requestID));
				return;
			}
		}
		else
		{
			requestHistory_.emplace(requestID, RequestHistory{
				account, now + std::chrono::milliseconds(GetClusterConfig().clientAdmission.reservationTtlMs)
			});
		}
		const auto pending = std::make_shared<PendingLogin>();
		pending->requestID = requestID;
		pending->account = account;
		pending->deadline = std::min(now + std::chrono::milliseconds(config_.requestTimeoutMs), requestHistory_.at(requestID).retryUntil);
		pending->callbacks.push_back(std::move(callback));
		pendingRequests_.emplace(requestID, pending);
		pendingAccounts_.emplace(account, requestID);
		auto* runtime = GetManagedRuntimeService();
		if (runtime == nullptr || !runtime->BeginValidateLoginAuth(account, password, {},
			[this, pending](const LoginAuthValidationResult& result) { OnAuthValidated(pending, result); }))
		{
			FailRequest(pending, 503, "AuthUnavailable", "account authentication is unavailable");
		}
	}

	bool LoginServer::IsCurrentRequest(const std::shared_ptr<PendingLogin>& request) const
	{
		const auto found = pendingRequests_.find(request->requestID);
		return found != pendingRequests_.end() && found->second == request;
	}

	void LoginServer::OnAuthValidated(const std::shared_ptr<PendingLogin>& request, const LoginAuthValidationResult& result)
	{
		if (!IsCurrentRequest(request))
		{
			return;
		}
		if (request->deadline <= std::chrono::steady_clock::now())
		{
			FailRequest(request, 504, "LoginTimeout", "account authentication timed out");
			return;
		}
		if (!result.IsSuccess)
		{
			FailRequest(request, result.StatusCode, "AuthRejected", result.Error);
			return;
		}
		// Managed AccountCollection defines canonical identity, including Unicode whitespace trimming.
		// Reconcile it before selection; concurrent aliases must share the same pending-account guard.
		if (result.Account.empty() || result.Account.size() > 1024 || result.Account.find('\0') != std::string::npos)
		{
			FailRequest(request, 503, "AuthUnavailable", "authentication returned an invalid account identity");
			return;
		}
		if (result.Account != request->account)
		{
			const auto current = pendingAccounts_.find(result.Account);
			if (current != pendingAccounts_.end() && current->second != request->requestID)
			{
				FailRequest(request, 409, "LoginInProgress", "another login for this account is in progress");
				return;
			}
			pendingAccounts_.erase(request->account);
			request->account = result.Account;
			pendingAccounts_.emplace(request->account, request->requestID);
		}
		std::vector<std::string> availableGates;
		for (const auto& [serverId, gate] : GetClusterConfig().gate)
		{
			(void)gate;
			if (GetInnerNetwork().HasRegisteredSession(serverId))
			{
				availableGates.push_back(serverId);
			}
		}
		LoginAuthValidationResult selection;
		auto* runtime = GetManagedRuntimeService();
		if (!loginOpen_ || runtime == nullptr
			|| !runtime->SelectLoginGate(result.Account, availableGates, selection))
		{
			FailRequest(request, 503, "GateUnavailable", "Gate selection is unavailable");
			return;
		}
		if (!selection.IsSuccess || config::FindGateConfig(GetClusterConfig(), selection.GateServerId) == nullptr
			|| !GetInnerNetwork().HasRegisteredSession(selection.GateServerId))
		{
			FailRequest(request, 503, "GateUnavailable", "assigned Gate is unavailable");
			return;
		}
		request->gateServerId = selection.GateServerId;
		const network::PrepareClientLoginReqMessage prepare{request->requestID, request->account};
		if (!GetInnerNetwork().Send(request->gateServerId,
			static_cast<std::uint32_t>(network::MessageID::SS::PrepareClientLoginReq), prepare.Serialize()))
		{
			FailRequest(request, 503, "GateUnavailable", "failed to send client admission request");
		}
	}

	void LoginServer::HandlePrepareResponse(const std::string& serverId, const std::vector<std::byte>& data)
	{
		network::PrepareClientLoginRspMessage response;
		if (!network::PrepareClientLoginRspMessage::TryDeserialize(data, response))
		{
			return;
		}
		const auto found = pendingRequests_.find(response.requestID);
		if (found == pendingRequests_.end())
		{
			return;
		}
		const auto request = found->second;
		if (request->gateServerId != serverId || response.account != request->account)
		{
			return;
		}
		if (request->deadline <= std::chrono::steady_clock::now())
		{
			FailRequest(request, 504, "LoginTimeout", "Gate reservation timed out");
			return;
		}
		if (!response.success)
		{
			FailRequest(request, response.statusCode, response.code, response.error);
			return;
		}
		const auto& endpoint = GetClusterConfig().gate.at(serverId).clientNetwork.publicEndpoint;
		CompleteRequest(request, HttpResponse{200, "OK", "application/json; charset=utf-8",
			boost::json::serialize(boost::json::object{
				{ "version", 1 }, { "requestID", request->requestID }, { "account", request->account },
				{ "gateServerId", serverId }, { "clientHost", endpoint.host }, { "clientPort", endpoint.port },
				{ "sessionId", std::to_string(response.sessionId) }, { "conv", response.conv },
				{ "admissionToken", response.admissionToken }, { "expiresAtUtc", response.expiresAtUtc }
			})});
		Logger::Info("LoginServer", "Login succeeded, account=" + request->account + ", gate=" + serverId
			+ ", requestID=" + request->requestID + ", clientSessionId=" + std::to_string(response.sessionId) + ".");
	}

	void LoginServer::FailRequest(const std::shared_ptr<PendingLogin>& request,
		int statusCode, const std::string& code, const std::string& error)
	{
		CompleteRequest(request, BuildFailure(statusCode, code, error, request->requestID));
	}

	void LoginServer::CompleteRequest(const std::shared_ptr<PendingLogin>& request, HttpResponse response)
	{
		if (!IsCurrentRequest(request))
		{
			return;
		}
		pendingAccounts_.erase(request->account);
		pendingRequests_.erase(request->requestID);
		const auto callbacks = std::move(request->callbacks);
		for (const auto& callback : callbacks)
		{
			callback(response);
		}
	}
}
