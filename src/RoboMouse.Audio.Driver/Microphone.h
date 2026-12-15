#pragma once
#include "PcmQueue.h"

static const GUID RoboMousePcm =
    {0x41b64aba, 0xa071, 0x4be5, {0x91, 0xc1, 0x89, 0x83, 0x1f, 0x60, 0xe0, 0x34}};

class Microphone
{
public:
    Microphone()
    {
        KeInitializeSpinLock(&lock);
    }

    NTSTATUS Write(PPCPROPERTY_REQUEST request)
    {
        if (request->Verb != KSPROPERTY_TYPE_SET || request->PropertyItem->Id != 1 ||
            request->ValueSize != PcmQueue::Packet || !request->Value)
            return STATUS_INVALID_PARAMETER;

        // Copy before raising IRQL. PortCls supplies a captured property value.
        UCHAR packet[PcmQueue::Packet];
        RtlCopyMemory(packet, request->Value, sizeof(packet));
        KIRQL old;
        KeAcquireSpinLock(&lock, &old);
        queue.Push(packet);
        KeReleaseSpinLock(&lock, old);
        request->ValueSize = 0;
        return STATUS_SUCCESS;
    }

    void Reset()
    {
        KIRQL old;
        KeAcquireSpinLock(&lock, &old);
        queue.Reset();
        KeReleaseSpinLock(&lock, old);
    }

    void Read(PUCHAR output, ULONG length)
    {
        KIRQL old;
        KeAcquireSpinLock(&lock, &old);
        queue.Read(output, length);
        KeReleaseSpinLock(&lock, old);
    }

private:
    KSPIN_LOCK lock;
    PcmQueue queue;
};
