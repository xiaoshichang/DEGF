#include "network/client/NetworkStatistics.h"
#include "ikcp.h"

#include <algorithm>

namespace de::server::engine::network
{
	void NetworkStatistics::Update(const IKCPCB& kcp)
	{
		const Peaks queues{ kcp.nsnd_que, kcp.nsnd_buf, kcp.nrcv_buf, kcp.nrcv_que };
		for (std::size_t i = 0; i < queues.size(); ++i)
			peaks_[i] = std::max(peaks_[i], queues[i]);

		const auto now = Clock::now();
		const auto elapsed = std::chrono::duration_cast<std::chrono::milliseconds>(now - started_).count();
		if (elapsed < 1000) return;

		last_.elapsedMs = static_cast<std::uint32_t>(elapsed);
		started_ = now;
		last_.peaks = peaks_;
		peaks_ = {};
		const std::array<Traffic*, 4> counters{ &udpSent, &udpReceived, &messagesSent, &messagesReceived };
		for (std::size_t i = 0; i < counters.size(); ++i)
		{
			last_.traffic[i] = *counters[i];
			completed_[i].count += counters[i]->count;
			completed_[i].bytes += counters[i]->bytes;
			*counters[i] = {};
		}
		const std::array<std::uint64_t, 3> totals{ kcp.original_segments, kcp.fast_retransmits, kcp.timeout_retransmits };
		for (std::size_t i = 0; i < totals.size(); ++i)
		{
			last_.segments[i] = totals[i] - previous_[i];
		}
		previous_ = totals;
	}

	std::vector<std::byte> NetworkStatistics::Reply(const IKCPCB& kcp, const std::vector<std::byte>& request)
	{
		// Big-endian version and sequence. Only the caller's own authenticated session is queried.
		const auto now = Clock::now();
		if (request.size() != 8 || request[0] != std::byte{} || request[1] != std::byte{} ||
			request[2] != std::byte{} || request[3] != std::byte{1} || now < nextReply_)
			return {};
		nextReply_ = now + std::chrono::milliseconds(500);

		std::vector<std::byte> result;
		result.reserve(228);
		result.insert(result.end(), request.begin(), request.end());
		auto put = [&](std::uint32_t value)
		{
			for (int shift = 24; shift >= 0; shift -= 8)
				result.push_back(static_cast<std::byte>((value >> shift) & 255));
		};
		auto put64 = [&](std::uint64_t value)
		{
			put(static_cast<std::uint32_t>(value >> 32));
			put(static_cast<std::uint32_t>(value));
		};

		put(last_.elapsedMs);
		const std::array<const Traffic*, 4> counters{ &udpSent, &udpReceived, &messagesSent, &messagesReceived };
		for (std::size_t i = 0; i < counters.size(); ++i)
		{
			const auto& period = last_.traffic[i];
			put64(completed_[i].count + counters[i]->count);
			put64(completed_[i].bytes + counters[i]->bytes);
			put(static_cast<std::uint32_t>(period.count));
			put(static_cast<std::uint32_t>(period.bytes));
			put(period.maximum);
		}
		put64(kcp.original_segments);
		put64(kcp.fast_retransmits);
		put64(kcp.timeout_retransmits);
		for (auto count : last_.segments) put(static_cast<std::uint32_t>(count));

		put(kcp.rx_srtt);
		put(kcp.rx_rttval);
		put(kcp.rx_rto);
		put(kcp.snd_wnd);
		put(kcp.rcv_wnd);
		put(kcp.rmt_wnd);
		put(kcp.cwnd);
		put(kcp.nocwnd);
		put(kcp.nsnd_que);
		put(kcp.nsnd_buf);
		put(kcp.nrcv_buf);
		put(kcp.nrcv_que);
		put(kcp.nsnd_que == 0 ? 0 : kcp.current - iqueue_entry(kcp.snd_queue.next, IKCPSEG, node)->ts);
		for (auto peak : last_.peaks) put(peak);
		return result;
	}
}
