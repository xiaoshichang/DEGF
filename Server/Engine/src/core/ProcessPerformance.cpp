#include "core/ProcessPerformance.h"

#include <algorithm>
#include <chrono>
#include <cmath>

#ifdef _WIN32
#include <windows.h>
#include <psapi.h>
#endif

namespace de::server::engine
{
	std::uint64_t UnixTimeMilliseconds()
	{
		using namespace std::chrono;
		return duration_cast<milliseconds>(system_clock::now().time_since_epoch()).count();
	}

	ProcessPerformanceSnapshot ProcessPerformanceSampler::Collect()
	{
		ProcessPerformanceSnapshot snapshot;
		snapshot.timestampMs = UnixTimeMilliseconds();

#ifdef _WIN32
		PROCESS_MEMORY_COUNTERS_EX memoryCounters{};
		if (::GetProcessMemoryInfo(
			::GetCurrentProcess(),
			reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&memoryCounters),
			sizeof(memoryCounters)
		) != FALSE)
		{
			snapshot.workingSetBytes = static_cast<std::uint64_t>(memoryCounters.WorkingSetSize);
		}

		FILETIME creation{}, exitTime{}, kernel{}, user{};
		const auto processors = ::GetActiveProcessorCount(ALL_PROCESSOR_GROUPS);
		if (processors && ::GetProcessTimes(::GetCurrentProcess(), &creation, &exitTime, &kernel, &user))
		{
			const auto now = std::chrono::steady_clock::now();
			const auto ticks = [](FILETIME time)
			{
				return (static_cast<std::uint64_t>(time.dwHighDateTime) << 32) | time.dwLowDateTime;
			};
			const auto total = ticks(kernel) + ticks(user);
			if (previousCpuTicks_ && total >= *previousCpuTicks_ && now > previousTime_)
			{
				// FILETIME counts 100 ns ticks. Use the actual interval, including any timer delay.
				using CpuTicks = std::chrono::duration<double, std::ratio<1, 10000000>>;
				const double capacity = CpuTicks(now - previousTime_).count() * processors;
				const double usage = static_cast<double>(total - *previousCpuTicks_) / capacity;
				snapshot.cpuBasisPoints = static_cast<std::uint16_t>(std::lround(std::clamp(usage, 0.0, 1.0) * 10000));
			}
			previousCpuTicks_ = total;
			previousTime_ = now;
		}
		else
		{
			previousCpuTicks_.reset();
		}
#endif

		return snapshot;
	}
}
