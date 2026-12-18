#pragma once

#include <cstdint>

namespace de::server::engine::network
{
	namespace MessageID
	{
		inline constexpr std::uint32_t kCategoryMask = 0xffff0000u;
		inline constexpr std::uint32_t kCSCategory = 0x00010000u;
		inline constexpr std::uint32_t kSSCategory = 0x00020000u;

		enum class CS : std::uint32_t
		{
			HandShakeReq = 0x00010001u,
			HandShakeRsp = 0x00010002u,
			HeartBeatNtf = 0x00010003u,
			LoginReq = 0x00010004u,
			LoginRsp = 0x00010005u,
			RpcNtf = 0x00010006u,
			AvatarMovementReportNtf = 0x00010007u,
			AvatarMovementNtf = 0x00010008u,
			AvatarMovementCorrectionNtf = 0x00010009u,
			LogoutReq = 0x0001000Au,
			LogoutRsp = 0x0001000Bu,
			NetworkStatsReq = 0x0001000Cu,
			NetworkStatsRsp = 0x0001000Du,
		};

		enum class SS : std::uint32_t
		{
			HandShakeReq = 0x00020001u,
			HandShakeRsp = 0x00020002u,
			HeartBeatWithDataNtf = 0x00020003u,
			AllNodeReadyNtf = 0x00020004u,
			GameReadyNtf = 0x00020005u,
			OpenGateNtf = 0x00020006u,
			CreateAvatarReq = 0x00020007u,
			CreateAvatarRsp = 0x00020008u,
			StubDistributeNtf = 0x00020009u,
			AvatarRpcNtf = 0x0002000Au,
			ServerRpcNtf = 0x0002000Bu,
			GmTotalEntityCountReq = 0x0002000Cu,
			GmTotalEntityCountRsp = 0x0002000Du,
			StubDistributeGateAck = 0x0002000Eu,
			SystemCommandNtf = 0x0002000Fu,
			GameNetworkReadyNtf = 0x00020010u,
			AvatarMovementNtf = 0x00020011u,
			PrepareClientLoginReq = 0x00020012u,
			PrepareClientLoginRsp = 0x00020013u,
			GateClientReadyNtf = 0x00020014u,
			LoginReadyNtf = 0x00020015u,
			OpenLoginNtf = 0x00020016u,
			LoginOpenedNtf = 0x00020017u,
			GateOnlineCountReq = 0x00020018u,
			GateOnlineCountRsp = 0x00020019u,
		};

		constexpr bool IsCS(std::uint32_t messageId)
		{
			return (messageId & kCategoryMask) == kCSCategory;
		}

		constexpr bool IsSS(std::uint32_t messageId)
		{
			return (messageId & kCategoryMask) == kSSCategory;
		}
	}
}
