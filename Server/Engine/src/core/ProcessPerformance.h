#pragma once

#include <chrono>
#include <cstdint>
#include <optional>

namespace de::server::engine
{
	struct ProcessPerformanceSnapshot
	{
		std::uint64_t workingSetBytes = 0;
		std::uint64_t timestampMs = 0;
		std::optional<std::uint16_t> cpuBasisPoints; // 10000 = 100% of the host's logical processors.
		std::optional<std::uint32_t> sessionCount;
		std::optional<std::uint32_t> entityCount;
		std::optional<std::uint32_t> avatarCount;
		std::optional<std::uint32_t> spaceCount;
		std::optional<std::uint32_t> onlineCount;
	};

	std::uint64_t UnixTimeMilliseconds();
	class ProcessPerformanceSampler
	{
	public:
		ProcessPerformanceSnapshot Collect();

	private:
		std::optional<std::uint64_t> previousCpuTicks_;
		std::chrono::steady_clock::time_point previousTime_;
	};
}
