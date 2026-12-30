using System.Numerics;
using ReeLib;
using ReeLib.Mot;

internal static class PackedTranslationChecks
{
    public static void Run()
    {
        foreach (int bits in new[] { 8, 12, 16 })
        {
            for (int pair = 0; pair < 3; pair++)
            {
                uint code = (uint)((bits / 4 << 16) | ((5 + pair) << 12));
                CheckPair(code, bits, pair);
            }
        }
        Console.WriteLine("PASS MOT 932 XY/YZ/ZX 8/12/16-bit decode, write and version conversion");
    }

    private static void CheckPair(uint code, int bits, int pair)
    {
        int mask = (1 << bits) - 1;
        int low = 0x1234 & mask, high = 0xABCD & mask;
        var packed = BitConverter.GetBytes(low | (high << bits))[..(bits / 4)];
        // The 12-bit pair is a big-endian 24-bit word. The other pairs use two scalars.
        if (bits == 12) Array.Reverse(packed);
        using var input = new MemoryStream();
        using (var writer = new BinaryWriter(input, System.Text.Encoding.UTF8, true))
        {
            writer.Write(code | (uint)TrackValueType.Vector3);
            writer.Write(3u);
            writer.Write(0u);
            writer.Write(52u);
            writer.Write(20u);
            foreach (float value in new float[] { 2, 3, 10, 20, 30, 0, 0, 0 }) writer.Write(value);
            writer.Write(new byte[packed.Length]);
            writer.Write(packed);
            writer.Write(Enumerable.Repeat((byte)0xFF, packed.Length).ToArray());
        }

        input.Position = 0;
        using var reader = new FileHandler(input);
        var track = new Track(MotVersion.MHWILDS_Updated, TrackValueType.Vector3);
        track.Read(reader);
        track.ReadFrameDataTranslation(reader);
        var expected = new Vector3(10, 20, 30);
        expected[pair] += 2f * low / mask;
        expected[(pair + 1) % 3] += 3f * high / mask;
        if (!(Vector3.Distance(track.translations![1], expected) < 0.00001f) || track.UnpackDataCount != 5)
            throw new Exception($"Wrong packed translation 0x{code:X}");

        var type = track.TranslationCompressionType;
        track.ChangeVersion(MotVersion.MHWILDS_Updated);
        using var output = new MemoryStream();
        using var handler = new FileHandler(output);
        track.WriteFrameDataTranslation(handler);
        if (track.Compression != code || !input.ToArray().AsSpan(52).SequenceEqual(output.ToArray()))
            throw new Exception($"Failed packed write 0x{code:X}");

        track.ChangeVersion(MotVersion.MHWILDS);
        // Legacy formats have no ZX pair. Preserve the vector at full precision.
        var legacyType = pair == 2 ? Vector3Decompression.LoadVector3sFull : type;
        if (track.TranslationCompressionType != legacyType)
            throw new Exception($"Changed axes during MOT 901 conversion of 0x{code:X}");
    }
}
