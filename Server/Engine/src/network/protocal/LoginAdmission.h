#pragma once

#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace de::server::engine::network
{
	bool TryNormalizeRequestID(const std::string& value, std::string& result);

	struct PrepareClientLoginReqMessage
	{
		std::string requestID;
		std::string account;
		std::vector<std::byte> Serialize() const;
		static bool TryDeserialize(const std::vector<std::byte>& data, PrepareClientLoginReqMessage& message);
	};

	struct PrepareClientLoginRspMessage
	{
		std::string requestID;
		std::string account;
		bool success = false;
		int statusCode = 503;
		std::string code;
		std::string error;
		std::uint64_t sessionId = 0;
		std::uint32_t conv = 0;
		std::string admissionToken;
		std::string expiresAtUtc;
		std::vector<std::byte> Serialize() const;
		static bool TryDeserialize(const std::vector<std::byte>& data, PrepareClientLoginRspMessage& message);
	};
}
