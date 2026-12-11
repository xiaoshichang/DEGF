#include "network/protocal/LoginAdmission.h"

#include <boost/json.hpp>

#include <charconv>
#include <cstring>
#include <limits>
#include <utility>

namespace de::server::engine::network
{
	namespace
	{
		std::vector<std::byte> Encode(const boost::json::object& object)
		{
			const auto text = boost::json::serialize(object);
			std::vector<std::byte> bytes(text.size());
			std::memcpy(bytes.data(), text.data(), text.size());
			return bytes;
		}

		bool Parse(const std::vector<std::byte>& bytes, boost::json::object& object)
		{
			if (bytes.empty() || bytes.size() > 16384)
			{
				return false;
			}
			boost::system::error_code error;
			auto value = boost::json::parse(boost::json::string_view(reinterpret_cast<const char*>(bytes.data()), bytes.size()), error);
			if (error || !value.is_object())
			{
				return false;
			}
			object = std::move(value.as_object());
			const auto* version = object.if_contains("version");
			return version != nullptr && version->is_int64() && version->as_int64() == 1;
		}

		bool ReadString(const boost::json::object& object, const char* key, std::string& target)
		{
			const auto* value = object.if_contains(key);
			if (value == nullptr || !value->is_string())
			{
				return false;
			}
			target = value->as_string().c_str();
			return target.size() == value->as_string().size();
		}

		bool ReadIdentity(const boost::json::object& object, std::string& requestID, std::string& account)
		{
			if (!ReadString(object, "requestID", requestID) || !ReadString(object, "account", account)
				|| account.empty() || account.size() > 1024)
			{
				return false;
			}
			return TryNormalizeRequestID(requestID, requestID);
		}
	}

	bool TryNormalizeRequestID(const std::string& value, std::string& result)
	{
		if (value.size() != 36)
		{
			return false;
		}
		std::string normalized(value);
		bool nonzero = false;
		for (std::size_t index = 0; index < normalized.size(); ++index)
		{
			auto& character = normalized[index];
			if (index == 8 || index == 13 || index == 18 || index == 23)
			{
				if (character != '-')
				{
					return false;
				}
				continue;
			}
			if (character >= 'A' && character <= 'F')
			{
				character = static_cast<char>(character - 'A' + 'a');
			}
			if (!((character >= '0' && character <= '9') || (character >= 'a' && character <= 'f')))
			{
				return false;
			}
			nonzero = nonzero || character != '0';
		}
		if (!nonzero)
		{
			return false;
		}
		result = std::move(normalized);
		return true;
	}

	std::vector<std::byte> PrepareClientLoginReqMessage::Serialize() const
	{
		return Encode({ { "version", 1 }, { "requestID", requestID }, { "account", account } });
	}

	bool PrepareClientLoginReqMessage::TryDeserialize(const std::vector<std::byte>& data, PrepareClientLoginReqMessage& message)
	{
		boost::json::object object;
		PrepareClientLoginReqMessage parsed;
		if (!Parse(data, object) || !ReadIdentity(object, parsed.requestID, parsed.account))
		{
			return false;
		}
		message = std::move(parsed);
		return true;
	}

	std::vector<std::byte> PrepareClientLoginRspMessage::Serialize() const
	{
		return Encode({ { "version", 1 }, { "requestID", requestID }, { "account", account }, { "success", success },
			{ "statusCode", statusCode }, { "code", code }, { "error", error }, { "sessionId", std::to_string(sessionId) },
			{ "conv", conv }, { "admissionToken", admissionToken }, { "expiresAtUtc", expiresAtUtc } });
	}

	bool PrepareClientLoginRspMessage::TryDeserialize(const std::vector<std::byte>& data, PrepareClientLoginRspMessage& message)
	{
		boost::json::object object;
		PrepareClientLoginRspMessage parsed;
		std::string session;
		if (!Parse(data, object) || !ReadIdentity(object, parsed.requestID, parsed.account)
			|| !ReadString(object, "code", parsed.code) || !ReadString(object, "error", parsed.error)
			|| !ReadString(object, "sessionId", session) || !ReadString(object, "admissionToken", parsed.admissionToken)
			|| !ReadString(object, "expiresAtUtc", parsed.expiresAtUtc))
		{
			return false;
		}
		const auto* success = object.if_contains("success");
		const auto* status = object.if_contains("statusCode");
		const auto* conv = object.if_contains("conv");
		if (success == nullptr || !success->is_bool() || status == nullptr || !status->is_int64()
			|| status->as_int64() < 100 || status->as_int64() > 599 || conv == nullptr
			|| !(conv->is_uint64() || (conv->is_int64() && conv->as_int64() >= 0)))
		{
			return false;
		}
		const auto convValue = conv->is_uint64() ? conv->as_uint64() : static_cast<std::uint64_t>(conv->as_int64());
		const auto result = std::from_chars(session.data(), session.data() + session.size(), parsed.sessionId);
		if (result.ec != std::errc() || result.ptr != session.data() + session.size()
			|| session != std::to_string(parsed.sessionId) || convValue > std::numeric_limits<std::uint32_t>::max())
		{
			return false;
		}
		parsed.success = success->as_bool();
		parsed.statusCode = static_cast<int>(status->as_int64());
		parsed.conv = static_cast<std::uint32_t>(convValue);
		if (parsed.success)
		{
			if (parsed.sessionId == 0 || parsed.conv == 0 || parsed.admissionToken.size() != 64 || parsed.expiresAtUtc.empty())
			{
				return false;
			}
			for (const auto character : parsed.admissionToken)
			{
				if (!((character >= '0' && character <= '9') || (character >= 'a' && character <= 'f')))
				{
					return false;
				}
			}
		}
		message = std::move(parsed);
		return true;
	}
}
