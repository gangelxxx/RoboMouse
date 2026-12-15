#pragma once

// PCM16 mono, 48 kHz. The writer and WaveRT reader hold the same spin lock.
class PcmQueue
{
public:
    static constexpr unsigned Packet = 960; // 10 ms
    static constexpr unsigned Capacity = Packet * 6;

    void Reset()
    {
        head = count = 0;
    }

    void Push(const unsigned char* data)
    {
        if (count + Packet > Capacity)
        {
            head = (head + Packet) % Capacity;
            count -= Packet;
        }
        unsigned tail = (head + count) % Capacity;
        unsigned first = Packet < Capacity - tail ? Packet : Capacity - tail;
        memcpy(bytes + tail, data, first);
        memcpy(bytes, data + first, Packet - first);
        count += Packet;
    }

    void Read(unsigned char* output, unsigned length)
    {
        unsigned available = count < length ? count : length;
        unsigned first = available < Capacity - head ? available : Capacity - head;
        memcpy(output, bytes + head, first);
        memcpy(output + first, bytes, available - first);
        memset(output + available, 0, length - available);
        head = (head + available) % Capacity;
        count -= available;
    }

private:
    unsigned head = 0;
    unsigned count = 0;
    unsigned char bytes[Capacity];
};
