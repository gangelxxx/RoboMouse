#include <cassert>
#include <cstring>
#include <deque>
#include <random>
#include "PcmQueue.h"

int main()
{
    PcmQueue queue;
    std::deque<unsigned char> expected;
    std::mt19937 random(42);
    unsigned char packet[PcmQueue::Packet];
    unsigned char output[PcmQueue::Capacity * 2];

    // Compare against a FIFO across arbitrary read boundaries and overruns.
    for (int iteration = 0; iteration < 10000; ++iteration)
    {
        if (iteration % 307 == 0)
        {
            queue.Reset();
            expected.clear();
        }
        if (iteration % 3 != 0)
        {
            for (auto& sample : packet)
                sample = static_cast<unsigned char>(random());
            queue.Push(packet);
            if (expected.size() + sizeof(packet) > PcmQueue::Capacity)
                expected.erase(expected.begin(), expected.begin() + sizeof(packet));
            expected.insert(expected.end(), packet, packet + sizeof(packet));
        }
        else
        {
            unsigned length = iteration % 51 == 0 ? sizeof(output) : random() % 3000;
            memset(output, 0xff, sizeof(output));
            queue.Read(output, length);
            for (unsigned i = 0; i < length; ++i)
            {
                assert(output[i] == (expected.empty() ? 0 : expected.front()));
                if (!expected.empty())
                    expected.pop_front();
            }
            if (length < sizeof(output))
                assert(output[length] == 0xff);
        }
    }
}
