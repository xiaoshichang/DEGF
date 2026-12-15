#include "network/protocal/Message.h"

#include <algorithm>
#include <cstring>
#include <limits>
#include <stdexcept>
#include <utility>

namespace de::server::engine::network
{
	namespace
	{
		void WriteUInt16BigEndian(std::uint8_t* buffer, std::uint16_t value)
		{
			buffer[0] = static_cast<std::uint8_t>((value >> 8u) & 0xffu);
			buffer[1] = static_cast<std::uint8_t>(value & 0xffu);
		}

		void WriteUInt32BigEndian(std::uint8_t* buffer, std::uint32_t value)
		{
			buffer[0] = static_cast<std::uint8_t>((value >> 24u) & 0xffu);
			buffer[1] = static_cast<std::uint8_t>((value >> 16u) & 0xffu);
			buffer[2] = static_cast<std::uint8_t>((value >> 8u) & 0xffu);
			buffer[3] = static_cast<std::uint8_t>(value & 0xffu);
		}

		void WriteUInt64BigEndian(std::uint8_t* buffer, std::uint64_t value)
		{
			buffer[0] = static_cast<std::uint8_t>((value >> 56u) & 0xffu);
			buffer[1] = static_cast<std::uint8_t>((value >> 48u) & 0xffu);
			buffer[2] = static_cast<std::uint8_t>((value >> 40u) & 0xffu);
			buffer[3] = static_cast<std::uint8_t>((value >> 32u) & 0xffu);
			buffer[4] = static_cast<std::uint8_t>((value >> 24u) & 0xffu);
			buffer[5] = static_cast<std::uint8_t>((value >> 16u) & 0xffu);
			buffer[6] = static_cast<std::uint8_t>((value >> 8u) & 0xffu);
			buffer[7] = static_cast<std::uint8_t>(value & 0xffu);
		}

		std::uint16_t ReadUInt16BigEndian(const std::uint8_t* buffer)
		{
			return static_cast<std::uint16_t>(
				(static_cast<std::uint16_t>(buffer[0]) << 8u)
				| static_cast<std::uint16_t>(buffer[1])
			);
		}

		std::uint32_t ReadUInt32BigEndian(const std::uint8_t* buffer)
		{
			return (static_cast<std::uint32_t>(buffer[0]) << 24u)
				| (static_cast<std::uint32_t>(buffer[1]) << 16u)
				| (static_cast<std::uint32_t>(buffer[2]) << 8u)
				| static_cast<std::uint32_t>(buffer[3]);
		}

		std::uint64_t ReadUInt64BigEndian(const std::uint8_t* buffer)
		{
			return (static_cast<std::uint64_t>(buffer[0]) << 56u)
				| (static_cast<std::uint64_t>(buffer[1]) << 48u)
				| (static_cast<std::uint64_t>(buffer[2]) << 40u)
				| (static_cast<std::uint64_t>(buffer[3]) << 32u)
				| (static_cast<std::uint64_t>(buffer[4]) << 24u)
				| (static_cast<std::uint64_t>(buffer[5]) << 16u)
				| (static_cast<std::uint64_t>(buffer[6]) << 8u)
				| static_cast<std::uint64_t>(buffer[7]);
		}

		std::vector<std::byte> ToByteVector(const std::uint8_t* data, std::size_t size)
		{
			std::vector<std::byte> bytes(size);
			if (size > 0)
			{
				std::memcpy(bytes.data(), data, size);
			}

			return bytes;
		}

		void AppendStringWithUInt16Length(std::vector<std::uint8_t>& bytes, std::size_t lengthOffset, std::size_t dataOffset, const std::string& value)
		{
			if (value.size() > static_cast<std::size_t>(std::numeric_limits<std::uint16_t>::max()))
			{
				throw std::invalid_argument("Message string field is too long.");
			}

			WriteUInt16BigEndian(bytes.data() + lengthOffset, static_cast<std::uint16_t>(value.size()));
			if (!value.empty())
			{
				std::memcpy(bytes.data() + dataOffset, value.data(), value.size());
			}
		}

		void AppendBytes(std::vector<std::uint8_t>& bytes, std::size_t lengthOffset, std::size_t dataOffset, const std::vector<std::byte>& value)
		{
			if (value.size() > static_cast<std::size_t>(std::numeric_limits<std::uint32_t>::max()))
			{
				throw std::invalid_argument("Message binary field is too long.");
			}

			WriteUInt32BigEndian(bytes.data() + lengthOffset, static_cast<std::uint32_t>(value.size()));
			if (!value.empty())
			{
				std::memcpy(bytes.data() + dataOffset, value.data(), value.size());
			}
		}
	}

	std::array<std::uint8_t, HeartBeatWithDataNtfMessage::kWireSize> HeartBeatWithDataNtfMessage::Serialize() const
	{
		std::array<std::uint8_t, kWireSize> bytes{};
		WriteUInt16BigEndian(bytes.data(), version);
		WriteUInt16BigEndian(bytes.data() + 2, reserved);
		WriteUInt64BigEndian(bytes.data() + 4, performance.workingSetBytes);
		WriteUInt64BigEndian(bytes.data() + 12, performance.timestampMs);
		WriteUInt16BigEndian(bytes.data() + 20, performance.cpuBasisPoints.value_or(kCpuUnavailable));
		WriteUInt32BigEndian(bytes.data() + 22, performance.sessionCount.value_or(kCountUnavailable));
		WriteUInt32BigEndian(bytes.data() + 26, performance.entityCount.value_or(kCountUnavailable));
		WriteUInt32BigEndian(bytes.data() + 30, performance.avatarCount.value_or(kCountUnavailable));
		WriteUInt32BigEndian(bytes.data() + 34, performance.spaceCount.value_or(kCountUnavailable));
		WriteUInt32BigEndian(bytes.data() + 38, performance.onlineCount.value_or(kCountUnavailable));
		return bytes;
	}

	bool HeartBeatWithDataNtfMessage::TryDeserialize(const void* data, std::size_t size, HeartBeatWithDataNtfMessage& message)
	{
		if (data == nullptr || size != kWireSize)
		{
			return false;
		}

		const auto* bytes = static_cast<const std::uint8_t*>(data);
		HeartBeatWithDataNtfMessage parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.reserved = ReadUInt16BigEndian(bytes + 2);
		parsed.performance.workingSetBytes = ReadUInt64BigEndian(bytes + 4);
		parsed.performance.timestampMs = ReadUInt64BigEndian(bytes + 12);
		const auto cpu = ReadUInt16BigEndian(bytes + 20);
		if (cpu != kCpuUnavailable)
		{
			if (cpu > 10000)
			{
				return false;
			}
			parsed.performance.cpuBasisPoints = cpu;
		}
		const auto readCount = [bytes](std::size_t offset) -> std::optional<std::uint32_t>
		{
			const auto count = ReadUInt32BigEndian(bytes + offset);
			if (count == kCountUnavailable)
			{
				return std::nullopt;
			}
			return count;
		};
		parsed.performance.sessionCount = readCount(22);
		parsed.performance.entityCount = readCount(26);
		parsed.performance.avatarCount = readCount(30);
		parsed.performance.spaceCount = readCount(34);
		parsed.performance.onlineCount = readCount(38);
		// The Windows UTC calendar conversion used for minute archives supports dates through year 3000.
		constexpr std::uint64_t kMaxTimestampMs = 32535215999999ULL;
		if (parsed.version != kCurrentVersion || parsed.reserved != 0
			|| parsed.performance.timestampMs == 0 || parsed.performance.timestampMs > kMaxTimestampMs)
		{
			return false;
		}

		message = parsed;
		return true;
	}

	std::array<std::uint8_t, ClientHandShakeMessage::kWireSize> ClientHandShakeMessage::Serialize() const
	{
		std::array<std::uint8_t, kWireSize> bytes{};
		WriteUInt16BigEndian(bytes.data(), version);
		WriteUInt16BigEndian(bytes.data() + 2, reserved);
		WriteUInt64BigEndian(bytes.data() + 4, sessionId);
		return bytes;
	}

	bool ClientHandShakeMessage::TryDeserialize(const void* data, std::size_t size, ClientHandShakeMessage& message)
	{
		if (data == nullptr || size != kWireSize)
		{
			return false;
		}

		const auto* bytes = static_cast<const std::uint8_t*>(data);
		ClientHandShakeMessage parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.reserved = ReadUInt16BigEndian(bytes + 2);
		parsed.sessionId = ReadUInt64BigEndian(bytes + 4);
		if (parsed.version != kCurrentVersion || parsed.reserved != 0 || parsed.sessionId == 0)
		{
			return false;
		}

		message = parsed;
		return true;
	}

	std::array<std::uint8_t, ClientHandShakeRequest::kWireSize> ClientHandShakeRequest::Serialize() const
	{
		std::array<std::uint8_t, kWireSize> bytes{};
		WriteUInt16BigEndian(bytes.data(), version);
		WriteUInt16BigEndian(bytes.data() + 2, reserved);
		WriteUInt64BigEndian(bytes.data() + 4, sessionId);
		std::memcpy(bytes.data() + 12, admissionToken.data(), admissionToken.size());
		return bytes;
	}

	bool ClientHandShakeRequest::TryDeserialize(const void* data, std::size_t size, ClientHandShakeRequest& message)
	{
		if (data == nullptr || size != kWireSize)
		{
			return false;
		}
		const auto* bytes = static_cast<const std::uint8_t*>(data);
		ClientHandShakeRequest parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.reserved = ReadUInt16BigEndian(bytes + 2);
		parsed.sessionId = ReadUInt64BigEndian(bytes + 4);
		if (parsed.version != kCurrentVersion || parsed.reserved != 0 || parsed.sessionId == 0)
		{
			return false;
		}
		std::memcpy(parsed.admissionToken.data(), bytes + 12, parsed.admissionToken.size());
		message = parsed;
		return true;
	}

	bool GuidBytes::IsEmpty() const
	{
		return std::all_of(
			bytes.begin(),
			bytes.end(),
			[](std::uint8_t value)
			{
				return value == 0;
			}
		);
	}

	bool LoginReqMessage::TryDeserialize(const void* data, std::size_t size, LoginReqMessage& message)
	{
		if (data == nullptr || size != kFixedWireSize)
		{
			return false;
		}
		const auto* bytes = static_cast<const std::uint8_t*>(data);
		LoginReqMessage parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.reserved = ReadUInt16BigEndian(bytes + 2);
		if (parsed.version != kCurrentVersion || parsed.reserved != 0)
		{
			return false;
		}
		message = parsed;
		return true;
	}

	std::vector<std::byte> LoginRspMessage::Serialize() const
	{
		std::vector<std::uint8_t> bytes(kFixedWireSize + error.size() + avatarData.size());
		WriteUInt16BigEndian(bytes.data(), version);
		bytes[2] = isSuccess ? 1 : 0;
		bytes[3] = reserved;
		WriteUInt32BigEndian(bytes.data() + 4, static_cast<std::uint32_t>(statusCode));
		std::memcpy(bytes.data() + 8, avatarId.bytes.data(), avatarId.bytes.size());
		AppendStringWithUInt16Length(bytes, 24, kFixedWireSize, error);
		AppendBytes(bytes, 26, kFixedWireSize + error.size(), avatarData);
		return ToByteVector(bytes.data(), bytes.size());
	}

	std::vector<std::byte> CreateAvatarReqMessage::Serialize() const
	{
		std::array<std::uint8_t, kWireSize> bytes{};
		WriteUInt16BigEndian(bytes.data(), version);
		WriteUInt16BigEndian(bytes.data() + 2, reserved);
		std::memcpy(bytes.data() + 4, avatarId.bytes.data(), avatarId.bytes.size());
		WriteUInt64BigEndian(bytes.data() + 20, clientSessionId);
		return ToByteVector(bytes.data(), bytes.size());
	}

	bool CreateAvatarReqMessage::TryDeserialize(const void* data, std::size_t size, CreateAvatarReqMessage& message)
	{
		if (data == nullptr || size != kWireSize)
		{
			return false;
		}

		const auto* bytes = static_cast<const std::uint8_t*>(data);
		CreateAvatarReqMessage parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.reserved = ReadUInt16BigEndian(bytes + 2);
		std::memcpy(parsed.avatarId.bytes.data(), bytes + 4, parsed.avatarId.bytes.size());
		parsed.clientSessionId = ReadUInt64BigEndian(bytes + 20);
		if (parsed.version != kCurrentVersion || parsed.avatarId.IsEmpty())
		{
			return false;
		}

		message = parsed;
		return true;
	}

	std::vector<std::byte> CreateAvatarRspMessage::Serialize() const
	{
		std::vector<std::uint8_t> bytes(kFixedWireSize + error.size() + avatarData.size());
		WriteUInt16BigEndian(bytes.data(), version);
		bytes[2] = isSuccess ? 1 : 0;
		bytes[3] = reserved;
		WriteUInt32BigEndian(bytes.data() + 4, static_cast<std::uint32_t>(statusCode));
		std::memcpy(bytes.data() + 8, avatarId.bytes.data(), avatarId.bytes.size());
		WriteUInt64BigEndian(bytes.data() + 24, clientSessionId);
		AppendStringWithUInt16Length(bytes, 32, kFixedWireSize, error);
		AppendBytes(bytes, 34, kFixedWireSize + error.size(), avatarData);
		return ToByteVector(bytes.data(), bytes.size());
	}

	bool CreateAvatarRspMessage::TryDeserialize(const void* data, std::size_t size, CreateAvatarRspMessage& message)
	{
		if (data == nullptr || size < kFixedWireSize)
		{
			return false;
		}

		const auto* bytes = static_cast<const std::uint8_t*>(data);
		CreateAvatarRspMessage parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.isSuccess = bytes[2] != 0;
		parsed.reserved = bytes[3];
		parsed.statusCode = static_cast<std::int32_t>(ReadUInt32BigEndian(bytes + 4));
		std::memcpy(parsed.avatarId.bytes.data(), bytes + 8, parsed.avatarId.bytes.size());
		parsed.clientSessionId = ReadUInt64BigEndian(bytes + 24);
		const auto errorLength = static_cast<std::size_t>(ReadUInt16BigEndian(bytes + 32));
		const auto avatarDataLength = static_cast<std::size_t>(ReadUInt32BigEndian(bytes + 34));
		if (parsed.version != kCurrentVersion || size != kFixedWireSize + errorLength + avatarDataLength)
		{
			return false;
		}

		parsed.error.assign(reinterpret_cast<const char*>(bytes + kFixedWireSize), errorLength);
		parsed.avatarData.resize(avatarDataLength);
		if (avatarDataLength > 0)
		{
			std::memcpy(parsed.avatarData.data(), bytes + kFixedWireSize + errorLength, avatarDataLength);
		}

		message = std::move(parsed);
		return true;
	}

	std::vector<std::byte> GateOnlineCountMessage::Serialize() const
	{
		std::vector<std::byte> data(count ? 12 : 8);
		auto* bytes = reinterpret_cast<std::uint8_t*>(data.data());
		WriteUInt64BigEndian(bytes, sampleId);
		if (count)
		{
			WriteUInt32BigEndian(bytes + 8, *count);
		}
		return data;
	}

	bool GateOnlineCountMessage::TryDeserialize(const std::vector<std::byte>& data, GateOnlineCountMessage& message)
	{
		if (data.size() != 8 && data.size() != 12)
		{
			return false;
		}
		const auto* bytes = reinterpret_cast<const std::uint8_t*>(data.data());
		message.sampleId = ReadUInt64BigEndian(bytes);
		message.count.reset();
		if (data.size() == 12)
		{
			message.count = ReadUInt32BigEndian(bytes + 8);
		}
		return message.sampleId != 0;
	}

	std::vector<std::byte> GmTotalEntityCountReqMessage::Serialize() const
	{
		std::array<std::uint8_t, kWireSize> bytes{};
		WriteUInt16BigEndian(bytes.data(), version);
		WriteUInt16BigEndian(bytes.data() + 2, reserved);
		WriteUInt64BigEndian(bytes.data() + 4, requestId);
		return ToByteVector(bytes.data(), bytes.size());
	}

	bool GmTotalEntityCountReqMessage::TryDeserialize(const void* data, std::size_t size, GmTotalEntityCountReqMessage& message)
	{
		if (data == nullptr || size != kWireSize)
		{
			return false;
		}

		const auto* bytes = static_cast<const std::uint8_t*>(data);
		GmTotalEntityCountReqMessage parsed;
		parsed.version = ReadUInt16BigEndian(bytes);
		parsed.reserved = ReadUInt16BigEndian(bytes + 2);
		parsed.requestId = ReadUInt64BigEndian(bytes + 4);
		if (parsed.version != kCurrentVersion || parsed.requestId == 0)
		{
			return false;
		}

		message = parsed;
		return true;
	}
}
