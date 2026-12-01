#pragma once

#include <array>
#include <atomic>
#include <cstddef>

namespace auralizer {

#ifdef _MSC_VER
#    pragma warning(push)
#    pragma warning(disable : 4324) // Intentional cache-line padding to prevent false sharing
#endif

template <typename T, std::size_t Capacity>
class SpscQueue
{
    static_assert(Capacity >= 2 && (Capacity & (Capacity - 1)) == 0,
                  "Capacity must be a power of two >= 2.");

public:
    bool try_push(const T& item) noexcept
    {
        const std::size_t head = head_.load(std::memory_order_relaxed);
        const std::size_t next = (head + 1u) & kMask;
        if (next == tail_.load(std::memory_order_acquire))
        {
            return false;
        }

        buffer_[head] = item;
        head_.store(next, std::memory_order_release);
        return true;
    }

    bool try_pop(T& out_item) noexcept
    {
        const std::size_t tail = tail_.load(std::memory_order_relaxed);
        if (tail == head_.load(std::memory_order_acquire))
        {
            return false;
        }

        out_item = buffer_[tail];
        tail_.store((tail + 1u) & kMask, std::memory_order_release);
        return true;
    }

private:
    static constexpr std::size_t kMask = Capacity - 1u;

    alignas(64) std::atomic<std::size_t> head_{ 0 };
    alignas(64) std::atomic<std::size_t> tail_{ 0 };
    std::array<T, Capacity> buffer_{};
};

#ifdef _MSC_VER
#    pragma warning(pop)
#endif

} // namespace auralizer
