#pragma once

#include <array>
#include <chrono>
#include <cstddef>
#include <cstdint>
#include <vector>

struct IKCPCB;

namespace de::server::engine::network
{
	// Owned by the same event loop as the session. A query never resets the sampling interval.
	struct NetworkStatistics
	{
		struct Traffic
		{
			std::uint64_t count = 0, bytes = 0;
			std::uint32_t maximum = 0;

			void Record(std::size_t size)
			{
				++count;
				bytes += size;
				if (size > maximum) maximum = static_cast<std::uint32_t>(size);
			}
		};

		Traffic udpSent, udpReceived, messagesSent, messagesReceived;
		void Update(const IKCPCB& kcp);
		std::vector<std::byte> Reply(const IKCPCB& kcp, const std::vector<std::byte>& request);

	private:
		using Clock = std::chrono::steady_clock;
		using Peaks = std::array<std::uint32_t, 4>;
		struct Period
		{
			std::array<Traffic, 4> traffic{};
			std::array<std::uint64_t, 3> segments{};
			Peaks peaks{};
			std::uint32_t elapsedMs = 0;
		};
		Period last_{};
		std::array<Traffic, 4> completed_{};
		Peaks peaks_{};
		std::array<std::uint64_t, 3> previous_{};
		Clock::time_point started_ = Clock::now();
		Clock::time_point nextReply_{};
	};
}
