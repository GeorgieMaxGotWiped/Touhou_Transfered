using System;
using System.Buffers.Binary;
using System.IO;
using TouhouTransfered.Core.Audio;

namespace TouhouTransfered.Tests;

public sealed class WavPcmReaderTests
{
    [Fact]
    public void TryReadPcm16_ParsesWithExtraChunksAndOddSizePadding()
    {
        byte[] pcm = [1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6, 0, 7, 0, 8, 0];
        byte[] wav = BuildWav(
            channels: 2,
            sampleRate: 44100,
            bitsPerSample: 16,
            audioFormat: 1,
            pcmData: pcm,
            includeJunkAndOddChunk: true,
            includeTrailingMeta: true);

        using var ms = new MemoryStream(wav);
        Assert.True(WavPcmReader.TryReadPcm16(ms, out WavPcmHeader header));
        Assert.Equal(2, header.Channels);
        Assert.Equal(44100, header.SampleRate);
        Assert.Equal(16, header.BitsPerSample);
        Assert.Equal(pcm.Length, header.DataLength);
        Assert.Equal(4, header.FrameCount);
        Assert.Equal(pcm, wav.AsSpan((int)header.DataOffset, header.DataLength).ToArray());
    }

    [Fact]
    public void TryReadPcm16_RejectsInvalidFormats()
    {
        // Not RIFF
        using (var ms = new MemoryStream([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]))
            Assert.False(WavPcmReader.TryReadPcm16(ms, out _));

        // Non-PCM (IEEE float = 3)
        using (var ms = new MemoryStream(BuildWav(2, 44100, 16, audioFormat: 3, [0, 0, 0, 0])))
            Assert.False(WavPcmReader.TryReadPcm16(ms, out _));

        // Non-16-bit
        using (var ms = new MemoryStream(BuildWav(2, 44100, 24, audioFormat: 1, [0, 0, 0, 0, 0, 0])))
            Assert.False(WavPcmReader.TryReadPcm16(ms, out _));

        // Empty data
        using (var ms = new MemoryStream(BuildWav(2, 44100, 16, audioFormat: 1, [])))
            Assert.False(WavPcmReader.TryReadPcm16(ms, out _));
    }

    [Fact]
    public void TryStitchPcm16Files_ConcatenatesPcmAndComputesLoopRange()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "touhou_wav_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            byte[] startPcm = [10, 0, 20, 0, 30, 0, 40, 0, 50, 0, 60, 0, 70, 0, 80, 0]; // 4 stereo frames
            byte[] loopPcm = [1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6]; // 3 stereo frames
            string startPath = Path.Combine(tempDir, "start.wav");
            string loopPath = Path.Combine(tempDir, "loop.wav");
            File.WriteAllBytes(startPath, BuildWav(2, 44100, 16, 1, startPcm, includeJunkAndOddChunk: true, includeTrailingMeta: true));
            File.WriteAllBytes(loopPath, BuildWav(2, 44100, 16, 1, loopPcm, includeJunkAndOddChunk: false, includeTrailingMeta: true));

            bool ok = WavPcmReader.TryStitchPcm16Files(
                startPath, loopPath, out byte[] stitched, out int sampleRate,
                out bool stereo, out int loopBegin, out int loopEnd);

            Assert.True(ok);
            Assert.Equal(44100, sampleRate);
            Assert.True(stereo);
            Assert.Equal(4, loopBegin);
            Assert.Equal(7, loopEnd);
            Assert.Equal([.. startPcm, .. loopPcm], stitched);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void TryStitchPcm16Files_RejectsMismatchedRateOrChannels()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "touhou_wav_mismatch_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string basePath = Path.Combine(tempDir, "base.wav");
            string diffRatePath = Path.Combine(tempDir, "rate.wav");
            string diffChPath = Path.Combine(tempDir, "ch.wav");
            File.WriteAllBytes(basePath, BuildWav(2, 44100, 16, 1, [0, 0, 0, 0]));
            File.WriteAllBytes(diffRatePath, BuildWav(2, 48000, 16, 1, [0, 0, 0, 0]));
            File.WriteAllBytes(diffChPath, BuildWav(1, 44100, 16, 1, [0, 0, 0, 0]));

            Assert.False(WavPcmReader.TryStitchPcm16Files(basePath, diffRatePath, out _, out _, out _, out _, out _));
            Assert.False(WavPcmReader.TryStitchPcm16Files(basePath, diffChPath, out _, out _, out _, out _, out _));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static byte[] BuildWav(
        short channels,
        int sampleRate,
        short bitsPerSample,
        short audioFormat,
        byte[] pcmData,
        bool includeJunkAndOddChunk = false,
        bool includeTrailingMeta = false)
    {
        using var body = new MemoryStream();
        WriteChunk(body, "WAVE"u8, Array.Empty<byte>(), rawHeaderOnly: true);

        if (includeJunkAndOddChunk)
        {
            WriteChunk(body, "JUNK"u8, new byte[28]);
            WriteChunk(body, "ODD "u8, [0x11, 0x22, 0x33]); // odd length chunk tests 2-byte alignment
        }

        byte[] fmt = new byte[16];
        int blockAlign = channels * (bitsPerSample / 8);
        BinaryPrimitives.WriteInt16LittleEndian(fmt.AsSpan(0, 2), audioFormat);
        BinaryPrimitives.WriteInt16LittleEndian(fmt.AsSpan(2, 2), channels);
        BinaryPrimitives.WriteInt32LittleEndian(fmt.AsSpan(4, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(fmt.AsSpan(8, 4), sampleRate * blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(fmt.AsSpan(12, 2), (short)blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(fmt.AsSpan(14, 2), bitsPerSample);
        WriteChunk(body, "fmt "u8, fmt);
        WriteChunk(body, "data"u8, pcmData);

        if (includeTrailingMeta)
        {
            WriteChunk(body, "smpl"u8, new byte[60]);
            WriteChunk(body, "LIST"u8, new byte[28]);
        }

        byte[] bodyBytes = body.ToArray();
        byte[] result = new byte[8 + bodyBytes.Length];
        "RIFF"u8.CopyTo(result.AsSpan(0, 4));
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4, 4), bodyBytes.Length);
        bodyBytes.CopyTo(result, 8);
        return result;
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> id, byte[] data, bool rawHeaderOnly = false)
    {
        stream.Write(id);
        if (rawHeaderOnly)
            return;

        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, data.Length);
        stream.Write(size);
        stream.Write(data);
        if ((data.Length & 1) != 0)
            stream.WriteByte(0);
    }
}
