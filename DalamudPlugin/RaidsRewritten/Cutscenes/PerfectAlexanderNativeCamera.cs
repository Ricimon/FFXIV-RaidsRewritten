using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace RaidsRewritten.Cutscenes;

internal sealed class PerfectAlexanderNativeCamera
{
    public const string Path = "chara/action/mon_sp/m0598/show/mon_sp001.tmb";
    private const float FilmHalfHeight = 7.00151f;
    private const int ChannelSize = 16;
    private const int KeySize = 24;
    // C168 uses node type 2 for position and type 3 for aim. The type is
    // encoded in bits 6–10 of the channel ID, independent of file order.
    private const ushort EyeChannel = 0x880;
    private const ushort TargetChannel = 0x8C0;

    internal readonly record struct Pose(Vector3 Eye, Vector3 Target, float FoV, float Weight);
    private readonly record struct Key(float Frame, float Value, float InTangent, float OutTangent);
    private readonly Dictionary<ushort, Key[]> curves = [];
    private readonly Vector3 origin;
    private readonly int duration;

    public PerfectAlexanderNativeCamera(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12 || !data[..4].SequenceEqual("TMLB"u8)) {
            throw InvalidCamera();
        }

        int cue = -1, curve = -1;
        int entries = Int(data, 8);

        for (int i = 0, entry = 12; i < entries; i++)
        {
            int size = Int(data, entry + 4);
            if (size < 8 || size > data.Length - entry) {
                throw InvalidCamera();
            }

            if (size == 56 && data.Slice(entry, 4).SequenceEqual("C168"u8)) {
                cue = entry;
            }

            entry += size;
        }
        if (cue < 0) {
            throw InvalidCamera();
        }

        int curveId = Int(data, cue + 20);
        duration = Int(data, cue + 12);

        for (int i = 0, entry = 12; i < entries; i++)
        {
            int size = Int(data, entry + 4);
            if (size == 32 && data.Slice(entry, 4).SequenceEqual("TMFC"u8) && Int(data, entry + 8) == curveId) {
                curve = entry; break;
            }

            entry += size;
        }

        if (duration <= 0 || curve < 0) {
            throw InvalidCamera();
        }

        int channels = Int(data, curve + 16);
        int firstChannel = checked(curve + 16 + Int(data, curve + 12));
        if (channels <= 0 || firstChannel < 0 || channels > (data.Length - firstChannel) / ChannelSize)
        { throw InvalidCamera(); }

        for (int i = 0; i < channels; i++)
        {
            int channel = firstChannel + i * ChannelSize;
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(data[channel..]);
            if (id is not (<= 2 or >= EyeChannel and <= EyeChannel + 2 or >= TargetChannel and <= TargetChannel + 2 or 0x974 or 0x976 or 0x97A))
            {
                continue;
            }
            if (id <= 2 && data[channel + 2] != 0) {
                continue;
            }

            int start = checked(channel + Int(data, channel + 4));
            int count = Int(data, channel + 8);

            if (count <= 0 || start < 0 || count > (data.Length - start) / KeySize) {
                throw InvalidCamera();
            }

            var keys = new Key[count];
            for (int j = 0; j < count; j++)
            {
                int key = start + j * KeySize;
                keys[j] = new(Float(data, key), Float(data, key + 8), Float(data, key + 12), Float(data, key + 16));

                if (j > 0 && keys[j].Frame <= keys[j - 1].Frame) {
                    throw InvalidCamera();
                }
            }

            if (!curves.TryAdd(id, keys)) {
                throw InvalidCamera();
            }
        }

        if (curves.Count != 12) {
            throw InvalidCamera();
        }

        origin = VectorAt(0, 0);
    }

    // The game updates the forced camera only while channel 0x97A is fully on.
    // Retain the previous shot when that channel drops between shots.
    public bool TrySample(float seconds, out Pose pose)
    {
        float frame = Math.Clamp(seconds * 30, 0, duration);
        pose = default;

        if (Sample(0x97A, frame) <= 0.995f) {
            return false;
        }

        float focalLength = Sample(0x974, frame);
        pose = new(origin + VectorAt(EyeChannel, frame), origin + VectorAt(TargetChannel, frame),
            2 * MathF.Atan(FilmHalfHeight / focalLength), Math.Clamp(Sample(0x976, frame), 0, 1));
        return true;
    }

    private Vector3 VectorAt(ushort first, float frame)
        => new(Sample(first, frame), Sample((ushort)(first + 1), frame), Sample((ushort)(first + 2), frame));

    private float Sample(ushort channel, float frame)
    {
        var keys = curves[channel];
        if (frame <= keys[0].Frame) { return keys[0].Value; }
        if (frame >= keys[^1].Frame) { return keys[^1].Value; }
        int lower = 0, upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            int middle = (lower + upper) / 2;
            if (frame < keys[middle].Frame) { upper = middle; }
            else { lower = middle; }
        }

        var a = keys[lower];
        var b = keys[upper];
        float span = b.Frame - a.Frame;
        float t = (frame - a.Frame) / span;
        float t2 = t * t, t3 = t2 * t;

        return (2 * t3 - 3 * t2 + 1) * a.Value + (t3 - 2 * t2 + t) * span * a.OutTangent
            + (-2 * t3 + 3 * t2) * b.Value + (t3 - t2) * span * b.InTangent;
    }

    private static int Int(ReadOnlySpan<byte> data, int index)
    {
        if ((uint)index > (uint)(data.Length - sizeof(int))) { throw InvalidCamera(); }
        return BinaryPrimitives.ReadInt32LittleEndian(data[index..]);
    }

    private static float Float(ReadOnlySpan<byte> data, int index)
    {
        float value = BitConverter.Int32BitsToSingle(Int(data, index));
        return float.IsFinite(value) ? value : throw InvalidCamera();
    }

    private static InvalidDataException InvalidCamera() => new("Perfect Alexander's original camera data has an unexpected format.");
}
