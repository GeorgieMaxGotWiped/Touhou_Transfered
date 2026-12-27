using System;
using System.Buffers.Binary;
using System.IO;

namespace TouhouTransfered.Core.Audio;

public readonly record struct WavPcmHeader(
    short Channels,
    int SampleRate,
    short BitsPerSample,
    long DataOffset,
    int DataLength)
{
    public int BytesPerFrame => Channels * (BitsPerSample / 8);
    public int FrameCount => BytesPerFrame > 0 ? DataLength / BytesPerFrame : 0;
    public int AlignedDataLength => FrameCount * BytesPerFrame;
}

public static class WavPcmReader
{
    private const uint ChunkRiff = 0x46464952; // "RIFF"
    private const uint FormatWave = 0x45564157; // "WAVE"
    private const uint ChunkFmt = 0x20746D66; // "fmt "
    private const uint ChunkData = 0x61746164; // "data"

    public static bool TryReadPcm16(Stream stream, out WavPcmHeader header)
    {
        header = default;
        if (!stream.CanRead || !stream.CanSeek)
            return false;

        long fileLength = stream.Length;
        if (fileLength < 12)
            return false;

        Span<byte> scratch = stackalloc byte[16];
        stream.Seek(0, SeekOrigin.Begin);
        if (!TryReadExact(stream, scratch[..12]))
            return false;

        if (BinaryPrimitives.ReadUInt32LittleEndian(scratch[..4]) != ChunkRiff ||
            BinaryPrimitives.ReadUInt32LittleEndian(scratch[8..12]) != FormatWave)
            return false;

        bool hasFmt = false;
        bool hasData = false;
        short channels = 0;
        int sampleRate = 0;
        short bitsPerSample = 0;
        long dataOffset = 0;
        int dataLength = 0;

        long pos = 12;
        while (pos <= fileLength - 8)
        {
            stream.Seek(pos, SeekOrigin.Begin);
            if (!TryReadExact(stream, scratch[..8]))
                return false;

            uint chunkId = BinaryPrimitives.ReadUInt32LittleEndian(scratch[..4]);
            uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(scratch[4..8]);
            long payloadStart = pos + 8;
            long remaining = fileLength - payloadStart;

            if (chunkId == ChunkFmt)
            {
                if (chunkSize < 16 || remaining < 16)
                    return false;
                if (!TryReadExact(stream, scratch[..16]))
                    return false;

                ushort audioFormat = BinaryPrimitives.ReadUInt16LittleEndian(scratch[..2]);
                ushort fmtChannels = BinaryPrimitives.ReadUInt16LittleEndian(scratch[2..4]);
                uint fmtSampleRate = BinaryPrimitives.ReadUInt32LittleEndian(scratch[4..8]);
                ushort fmtBitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(scratch[14..16]);

                if (audioFormat != 1 || fmtChannels is not (1 or 2) ||
                    fmtSampleRate == 0 || fmtSampleRate > int.MaxValue || fmtBitsPerSample != 16)
                    return false;

                channels = (short)fmtChannels;
                sampleRate = (int)fmtSampleRate;
                bitsPerSample = (short)fmtBitsPerSample;
                hasFmt = true;
            }
            else if (chunkId == ChunkData)
            {
                long clamped = Math.Min((long)chunkSize, remaining);
                if (clamped <= 0 || clamped > int.MaxValue)
                    return false;

                dataOffset = payloadStart;
                dataLength = (int)clamped;
                hasData = true;
            }

            if (hasFmt && hasData)
            {
                header = new WavPcmHeader(channels, sampleRate, bitsPerSample, dataOffset, dataLength);
                return header.FrameCount > 0;
            }

            long paddedSize = (long)chunkSize + (chunkSize & 1u);
            if (paddedSize > fileLength - payloadStart)
                break;

            pos = payloadStart + paddedSize;
        }

        return false;
    }

    public static bool TryReadPcm16File(string path, out WavPcmHeader header)
    {
        header = default;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return TryReadPcm16(fs, out header);
    }

    public static bool TryStitchPcm16Files(
        string startPath,
        string loopPath,
        out byte[] pcmData,
        out int sampleRate,
        out bool stereo,
        out int loopBeginFrame,
        out int loopEndFrame)
    {
        pcmData = Array.Empty<byte>();
        sampleRate = 0;
        stereo = false;
        loopBeginFrame = 0;
        loopEndFrame = 0;

        using var startStream = new FileStream(startPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var loopStream = new FileStream(loopPath, FileMode.Open, FileAccess.Read, FileShare.Read);

        if (!TryReadPcm16(startStream, out WavPcmHeader startHeader) ||
            !TryReadPcm16(loopStream, out WavPcmHeader loopHeader))
            return false;

        if (startHeader.Channels != loopHeader.Channels ||
            startHeader.SampleRate != loopHeader.SampleRate ||
            startHeader.BitsPerSample != 16 ||
            loopHeader.BitsPerSample != 16)
            return false;

        int startBytes = startHeader.AlignedDataLength;
        int loopBytes = loopHeader.AlignedDataLength;
        if (startBytes <= 0 || loopBytes <= 0 || startBytes > int.MaxValue - loopBytes)
            return false;

        int startFrames = startHeader.FrameCount;
        int loopFrames = loopHeader.FrameCount;
        if (startFrames > int.MaxValue - loopFrames)
            return false;

        byte[] buffer = new byte[startBytes + loopBytes];
        startStream.Seek(startHeader.DataOffset, SeekOrigin.Begin);
        startStream.ReadExactly(buffer.AsSpan(0, startBytes));
        loopStream.Seek(loopHeader.DataOffset, SeekOrigin.Begin);
        loopStream.ReadExactly(buffer.AsSpan(startBytes, loopBytes));

        pcmData = buffer;
        sampleRate = startHeader.SampleRate;
        stereo = startHeader.Channels == 2;
        loopBeginFrame = startFrames;
        loopEndFrame = startFrames + loopFrames;
        return true;
    }

    private static bool TryReadExact(Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer[total..]);
            if (read <= 0)
                return false;
            total += read;
        }
        return true;
    }
}
