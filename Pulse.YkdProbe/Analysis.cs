using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Pulse.Core;
using Pulse.FS;

namespace Pulse.YkdProbe
{
    internal static class MatrixInspector
    {
        private static readonly string[] VectorNames = { "scale", "rotation", "position", "pivot", "extra" };

        public static string Describe(byte[] matrix)
        {
            StringBuilder sb = new();
            float[] values = Enumerable.Range(0, 20).Select(i => BitConverter.ToSingle(matrix, i * 4)).ToArray();

            sb.AppendLine("  5 x Vector4 (float32 little endian):");
            for (int v = 0; v < 5; v++)
            {
                sb.Append("    ").Append(VectorNames[v].PadRight(9)).Append(": (");
                for (int c = 0; c < 4; c++)
                {
                    if (c > 0)
                        sb.Append(", ");

                    sb.Append(values[v * 4 + c].ToString("0.######", CultureInfo.InvariantCulture));
                }

                sb.Append(')');

                if (v == 1)
                {
                    float rx = values[4] * 180.0f / MathF.PI;
                    float ry = values[5] * 180.0f / MathF.PI;
                    float rz = values[6] * 180.0f / MathF.PI;
                    sb.Append($"  degrees: ({rx:0.##}, {ry:0.##}, {rz:0.##})");
                }

                sb.AppendLine();
            }

            sb.Append("  pulse view (byte-swapped int32): ");
            for (int i = 0; i < 20; i++)
                sb.Append(WordLE(matrix, i).ToString("X8", CultureInfo.InvariantCulture)).Append(i == 19 ? string.Empty : " ");

            sb.AppendLine();
            return sb.ToString();
        }

        public static bool IsTransform(byte[] matrix)
        {
            if (matrix == null)
                return false;

            float[] values = Enumerable.Range(0, 20).Select(i => BitConverter.ToSingle(matrix, i * 4)).ToArray();
            return values.All(v => !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 1e6);
        }

        public static int WordLE(byte[] matrix, int index)
        {
            return BitConverter.ToInt32(matrix, index * 4);
        }
    }

    internal sealed class RoundTripResult
    {
        public bool ReadOk;
        public bool WriteOk;
        public bool Equal;
        public string Error;
        public int InputLength;
        public int OutputLength;
        public int FirstDifference = -1;
        public int DifferenceCount;
        public int Blocks;
        public int Entries;
        public int FrameGroups;
        public int Frames;
        public int Resources;

        public string Summary
        {
            get
            {
                if (!ReadOk)
                    return "read FAILED: " + Error;

                if (!WriteOk)
                    return $"read ok ({Blocks} blocks, {Resources} resources), write FAILED: {Error}";

                if (Equal)
                    return $"read/write byte-identical ({InputLength} bytes)";

                return $"read ok, write differs: {DifferenceCount} byte(s), first at 0x{FirstDifference:X}, length {InputLength} -> {OutputLength}";
            }
        }
    }

    internal static class PulseRoundTrip
    {
        public static RoundTripResult Check(byte[] data)
        {
            RoundTripResult result = new() { InputLength = data.Length };

            YkdFile file;
            try
            {
                using MemoryStream input = new(data, false);
                file = input.ReadContent<YkdFile>();
                result.ReadOk = true;

                result.Blocks = file.Blocks.Length;
                result.Entries = file.Blocks.Sum(b => b.Entries.Length);
                result.FrameGroups = file.Blocks.Sum(b => b.Entries.Sum(e => e.Frames.Length));
                result.Frames = file.Blocks.Sum(b => b.Entries.Sum(e => e.Frames.Sum(f => f.Count)));
                result.Resources = file.Resources.Resources.Length;
            }
            catch (Exception ex)
            {
                result.Error = ex.GetType().Name + ": " + ex.Message;
                return result;
            }

            try
            {
                using MemoryStream output = new();
                file.WriteToStream(output);
                result.WriteOk = true;

                byte[] written = output.ToArray();
                result.OutputLength = written.Length;
                Compare(data, written, result);
            }
            catch (Exception ex)
            {
                result.Error = ex.GetType().Name + ": " + ex.Message;
            }

            return result;
        }

        private static void Compare(byte[] original, byte[] written, RoundTripResult result)
        {
            int common = Math.Min(original.Length, written.Length);
            for (int i = 0; i < common; i++)
            {
                if (original[i] == written[i])
                    continue;

                result.DifferenceCount++;
                if (result.FirstDifference < 0)
                    result.FirstDifference = i;
            }

            if (original.Length != written.Length)
                result.DifferenceCount += Math.Abs(original.Length - written.Length);

            result.Equal = result.DifferenceCount == 0 && original.Length == written.Length;
        }
    }
}
