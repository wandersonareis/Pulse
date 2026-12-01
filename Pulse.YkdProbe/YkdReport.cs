using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Pulse.YkdProbe
{
    internal sealed class YkdReportInput
    {
        public string Package;
        public string EntryName;
        public byte[] Data;
        public RawYkd Raw;
        public RoundTripResult RoundTrip;
        public HashSet<string> TextureNames;
        public int MaxFrames = 24;
    }

    internal static class YkdReport
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static string SummaryHeader()
        {
            return string.Join('\t',
                "package", "file", "bytes", "unknown1", "u2", "u3", "u4", "u5",
                "blocks", "entries", "frameGroups", "frames", "resources",
                "pulse", "roundTrip", "transform", "warnings");
        }

        public static string SummaryLine(YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            List<string> warnings = Checks(input);
            string transform = MatrixInspector.IsTransform(raw.Background?.Matrix) ? "5xVector4" : "unknown";

            return string.Join('\t',
                input.Package,
                input.EntryName,
                input.Data.Length.ToString(Invariant),
                raw.Unknown1.ToString(Invariant),
                raw.U2.ToString(Invariant),
                raw.U3.ToString(Invariant),
                raw.U4.ToString(Invariant),
                raw.U5.ToString(Invariant),
                (raw.Blocks.Count + 1).ToString(Invariant),
                raw.Blocks.Sum(b => b.Entries.Length).ToString(Invariant),
                raw.Blocks.Sum(b => b.Entries.Sum(e => e.Frames.Length)).ToString(Invariant),
                raw.Blocks.Sum(b => b.Entries.Sum(e => e.Frames.Sum(f => f.Count))).ToString(Invariant),
                raw.Resources.Count.ToString(Invariant),
                input.RoundTrip.ReadOk ? "ok" : "FAIL",
                input.RoundTrip.Equal ? "identical" : (input.RoundTrip.WriteOk ? "differs" : "FAIL"),
                transform,
                warnings.Count == 0 ? "-" : string.Join(" | ", warnings));
        }

        public static string Detail(YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            StringBuilder sb = new();

            sb.AppendLine($"=== {input.Package} :: {input.EntryName} ===");
            sb.AppendLine($"size: {input.Data.Length} bytes, sha256: {ShortHash(input.Data)}");
            sb.AppendLine("header: " + string.Join(", ",
                $"magic=0x{(uint)raw.Magic:X8}",
                $"unknown1={raw.Unknown1} (0x{raw.Unknown1:X8})",
                $"u2={raw.U2}", $"u3={raw.U3}", $"u4={raw.U4}", $"u5={raw.U5}",
                $"dummy={raw.Dummy}"));
            sb.AppendLine($"layout: resources table @0x{raw.ResourceTable.Position:X}, " +
                          $"end @0x{raw.End:X}, trailing bytes={raw.TrailingBytes}");
            sb.AppendLine("PULSE: " + input.RoundTrip.Summary);
            if (input.RoundTrip.ReadOk)
                sb.AppendLine($"PULSE counts: blocks={input.RoundTrip.Blocks} (raw bg+blocks={raw.Blocks.Count + 1}), " +
                              $"entries={input.RoundTrip.Entries} (raw={raw.Blocks.Sum(b => b.Entries.Length)}), " +
                              $"frameGroups={input.RoundTrip.FrameGroups} (raw={raw.Blocks.Sum(b => b.Entries.Sum(e => e.Frames.Length))}), " +
                              $"frames={input.RoundTrip.Frames} (raw={raw.Blocks.Sum(b => b.Entries.Sum(e => e.Frames.Sum(f => f.Count)))}), " +
                              $"resources={input.RoundTrip.Resources} (raw={raw.Resources.Count})");
            sb.AppendLine();

            AppendBlock(sb, raw, raw.Background, 0, input.MaxFrames);

            for (int i = 0; i < raw.Blocks.Count; i++)
                AppendBlock(sb, raw, raw.Blocks[i], i + 1, input.MaxFrames);

            AppendResources(sb, input);
            AppendChecks(sb, input);
            return sb.ToString();
        }

        private static void AppendBlock(StringBuilder sb, RawYkd raw, RawBlock block, int index, int maxFrames)
        {
            sb.AppendLine($"BLOCK[{index}] {(block.IsFirst ? "background" : "")} @0x{block.Position:X}");
            sb.AppendLine($"  type={block.Type}, index={block.Index}, associatedIndex={block.AssociatedIndex}, " +
                          $"unknown={block.Unknown} (0x{block.Unknown:X8})");
            AppendTable(sb, raw, block.EntriesTable, "entries table", "  ");

            sb.AppendLine($"  entries: {block.Entries.Length}, layout end @0x{block.EntriesEnd:X}, " +
                          $"pulse cursor after entries @0x{block.PulseCursorAfterEntries:X}");
            sb.AppendLine($"  tail: {block.Tail.Kind} @0x{block.Tail.Position:X}, {block.Tail.Length} bytes" +
                          (block.Tail.Words == null || block.Tail.Words.Length == 0
                              ? string.Empty
                              : ", words: " + JoinWords(block.Tail.Words)));
            sb.AppendLine("  matrix:");
            sb.Append(MatrixInspector.Describe(block.Matrix));

            int expected = block.EntriesTable.End;
            for (int i = 0; i < block.Entries.Length; i++)
            {
                RawEntry entry = block.Entries[i];
                bool isSequential = block.EntriesTable.Offsets[i] == expected;
                expected = Math.Max(expected, entry.End);

                AppendEntry(sb, raw, entry, i, isSequential, maxFrames);
            }

            if (block.Entries.Length == 0)
                sb.AppendLine("  (no entries)");

            sb.AppendLine();
        }

        private static void AppendEntry(StringBuilder sb, RawYkd raw, RawEntry entry, int index, bool isSequential, int maxFrames)
        {
            sb.AppendLine($"  ENTRY[{index}] \"{entry.Name}\" @0x{entry.Position:X}, ends @0x{entry.End:X}" +
                          $", sequential={YesNo(isSequential)}, nonAsciiName={YesNo(entry.NameHasNonAscii)}");
            AppendTable(sb, raw, entry.FramesTable, "frames table", "    ");

            for (int i = 0; i < entry.Frames.Length; i++)
                AppendFrames(sb, entry.Frames[i], i, maxFrames);

            if (!entry.FrameOffsetsAreSequential)
                sb.AppendLine("    WARNING: frame group offsets are not sequential; Pulse reads them sequentially and would misparse them.");
        }

        private static void AppendFrames(StringBuilder sb, RawFrames frames, int index, int maxFrames)
        {
            sb.AppendLine($"    FRAMES[{index}] @0x{frames.Position:X}, count={frames.Count}, " +
                          $"u1={frames.Unknown1}, u2={frames.Unknown2} (0x{frames.Unknown2:X8}), u3={frames.Unknown3}, " +
                          $"ends @0x{frames.End:X}");
            sb.AppendLine($"      sequential frames={YesNo(frames.OffsetsAreSequential)}, paddingZero={YesNo(frames.PaddingAllZero)}");

            int shown = Math.Min(frames.Frames.Length, maxFrames);
            sb.AppendLine("      idx      U1        U2       U3        U4        U5        U6         X         Y");
            for (int i = 0; i < shown; i++)
            {
                RawFrame frame = frames.Frames[i];
                sb.AppendLine(string.Format(Invariant,
                    "      {0,3} {1,7} {2,8:0.###} {3,8} {4,9} {5,9:0.###} {6,9:0.###} {7,9:0.###} {8,9:0.###}",
                    i, frame.Unknown1, frame.Unknown2, frame.Unknown3, frame.Unknown4,
                    frame.Unknown5, frame.Unknown6, frame.X, frame.Y));
            }

            if (frames.Frames.Length > shown)
                sb.AppendLine($"      ... {frames.Frames.Length - shown} more");

            if (frames.Frames.Length > 0)
                sb.AppendLine("      " + AnalyzeFrames(frames.Frames));
        }

        private static string AnalyzeFrames(RawFrame[] frames)
        {
            List<string> parts = new();

            int[] u1 = frames.Select(f => f.Unknown1).ToArray();
            List<int> u1Unique = u1.Distinct().ToList();
            bool monotonic = true;
            for (int i = 1; i < u1.Length; i++)
                if (u1[i] < u1[i - 1])
                    monotonic = false;

            parts.Add($"U1: {(u1Unique.Count <= 12 ? string.Join(",", u1Unique) : u1Unique.Count + " distinct")}" +
                      $"{(u1Unique.Count > 1 ? (monotonic ? ", monotonic" : ", NOT monotonic") : "")}" +
                      $"{(u1.SequenceEqual(Enumerable.Range(0, u1.Length)) ? ", equals index" : "")}");

            float xMin = frames.Min(f => f.X), xMax = frames.Max(f => f.X);
            float yMin = frames.Min(f => f.Y), yMax = frames.Max(f => f.Y);
            bool integral = frames.All(f => IsIntegral(f.X) && IsIntegral(f.Y));
            parts.Add($"X: {xMin:0.###}..{xMax:0.###}, Y: {yMin:0.###}..{yMax:0.###}" +
                      $"{(integral ? " (integers)" : "")}" +
                      $"{(xMin == xMax && yMin == yMax ? ", static position" : "")}");

            parts.Add($"U3: {DescribeInts(frames.Select(f => f.Unknown3))}");
            parts.Add($"U4: {DescribeInts(frames.Select(f => f.Unknown4))}");
            parts.Add($"U2: {DescribeFloats(frames.Select(f => f.Unknown2))}");
            parts.Add($"U5: {DescribeFloats(frames.Select(f => f.Unknown5))}");
            parts.Add($"U6: {DescribeFloats(frames.Select(f => f.Unknown6))}");
            return string.Join("; ", parts);
        }

        private static string DescribeInts(IEnumerable<int> values)
        {
            List<int> unique = values.Distinct().OrderBy(v => v).ToList();
            return unique.Count <= 6
                ? string.Join(",", unique)
                : $"{unique.Count} distinct, {unique.Min()}..{unique.Max()}";
        }

        private static string DescribeFloats(IEnumerable<float> values)
        {
            List<float> list = values.ToList();
            List<float> unique = list.Distinct().OrderBy(v => v).ToList();
            return unique.Count <= 6
                ? string.Join(",", unique.Select(v => v.ToString("0.###", Invariant)))
                : $"{unique.Count} distinct, {unique.Min():0.###}..{unique.Max():0.###}";
        }

        private static bool IsIntegral(float value)
        {
            return Math.Abs(value - MathF.Round(value)) < 1e-4f;
        }

        private static void AppendResources(StringBuilder sb, YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            sb.AppendLine($"RESOURCES @0x{raw.ResourceTable.Position:X}");
            AppendTable(sb, raw, raw.ResourceTable, "resources table", "  ");

            int[] duplicates = raw.Resources.GroupBy(r => r.Index).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            if (duplicates.Length > 0)
                sb.AppendLine("  duplicate resource indexes: " + string.Join(",", duplicates));

            for (int i = 0; i < raw.Resources.Count; i++)
                AppendResource(sb, input, raw.Resources[i], i);

            int found = raw.Resources.Count(r => input.TextureNames.Contains(r.Name));
            sb.AppendLine($"  texture match: {found}/{raw.Resources.Count} names found in this WPD package");
            sb.AppendLine("  resource types: " + string.Join(", ",
                raw.Resources.GroupBy(r => r.Type).OrderBy(g => g.Key)
                    .Select(g => $"{TypeName(g.Key)}={g.Count()}")));
            sb.AppendLine("  flags: " + string.Join(", ",
                raw.Resources.Where(r => r.Type is 0 or 5)
                    .Select(r => r.Words[6])
                    .GroupBy(v => v).OrderBy(g => g.Key)
                    .Select(g => $"0x{g.Key:X}={g.Count()}")));
            sb.AppendLine();
        }

        private static void AppendResource(StringBuilder sb, YkdReportInput input, RawResource resource, int index)
        {
            bool textures = input.TextureNames.Contains(resource.Name);
            sb.AppendLine($"  RESOURCE[{index}] @0x{resource.Position:X} type={TypeName(resource.Type)}({resource.Type}) " +
                          $"index={resource.Index} name=\"{resource.Name}\" texture={(textures ? "found" : "MISSING")}");
            sb.AppendLine($"    dummy2={resource.Dummy2}, dummy3={resource.Dummy3}");

            switch (resource.Type)
            {
                case 0: // Fragment
                    sb.AppendLine($"    source=({resource.Words[0]},{resource.Words[1]},{resource.Words[2]},{resource.Words[3]}) " +
                                  $"view=({resource.Words[4]},{resource.Words[5]}) flags=0x{resource.Words[6]:X} " +
                                  $"unknown5={resource.Words[7]}");
                    sb.AppendLine("    colors: " + DescribeColors(resource.Words, 8));
                    break;
                case 3: // Full
                    sb.AppendLine($"    unknownData={string.Join(" ", resource.Words.Take(4).Select(w => w.ToString("X8", Invariant)))} " +
                                  $"view=({resource.Words[4]},{resource.Words[5]})");
                    sb.AppendLine("    colors: " + DescribeColors(resource.Words, 6));
                    sb.AppendLine($"    unknown1={resource.Words[10]}, unknown2={resource.Words[11]}");
                    break;
                case 5: // Extra
                    sb.AppendLine($"    source=({resource.Words[0]},{resource.Words[1]},{resource.Words[2]},{resource.Words[3]}) " +
                                  $"view=({resource.Words[4]},{resource.Words[5]}) flags=0x{resource.Words[6]:X} " +
                                  $"unknown5={resource.Words[7]}");
                    sb.AppendLine("    colors: " + DescribeColors(resource.Words, 8));
                    sb.AppendLine($"    tail={string.Join(" ", resource.Words.Skip(12).Select(w => w.ToString("X8", Invariant)))}");
                    break;
                case 1: // Empty
                    break;
            }
        }

        private static string DescribeColors(int[] words, int start)
        {
            return $"TL={Color(words[start])} BL={Color(words[start + 1])} " +
                   $"TR={Color(words[start + 2])} BR={Color(words[start + 3])}";
        }

        private static string Color(int bgra)
        {
            return $"0x{unchecked((uint)bgra):X8}";
        }

        private static void AppendTable(StringBuilder sb, RawYkd raw, RawOffsetTable table, string label, string indent)
        {
            sb.AppendLine($"{indent}{label}: @0x{table.Position:X}, count={table.Count}, " +
                          $"u1={raw.DescribeValue(table.Unknown1)}, " +
                          $"u2={raw.DescribeValue(table.Unknown2)}, " +
                          $"u3={raw.DescribeValue(table.Unknown3)}, " +
                          $"end=0x{table.End:X}, paddingZero={YesNo(table.PaddingAllZero)}");
        }

        private static List<string> Checks(YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            List<string> warnings = new();

            if (!input.RoundTrip.ReadOk)
                warnings.Add("pulse-read-failed");
            else if (!input.RoundTrip.Equal)
                warnings.Add("roundtrip-differs");

            if (raw.TrailingBytes > 0)
                warnings.Add($"trailing-{raw.TrailingBytes}b");

            if (!raw.Background.EntriesTable.PaddingAllZero || !raw.BlockTable.PaddingAllZero ||
                !raw.ResourceTable.PaddingAllZero)
                warnings.Add("nonzero-padding");

            foreach (RawBlock block in raw.Blocks)
            {
                if (block.PulseCursorAfterEntries != block.EntriesEnd)
                    warnings.Add("block-entries-not-ascending");

                foreach (RawEntry entry in block.Entries)
                    if (!entry.FrameOffsetsAreSequential)
                        warnings.Add("frames-not-sequential");
            }

            if (raw.Resources.Count == 0)
                warnings.Add("no-resources");
            else
            {
                int missing = raw.Resources.Count(r => !input.TextureNames.Contains(r.Name));
                if (missing > 0)
                    warnings.Add($"missing-textures-{missing}");
            }

            return warnings.Distinct().ToList();
        }

        private static void AppendChecks(StringBuilder sb, YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            sb.AppendLine("CHECKS:");

            void Line(bool ok, string text)
            {
                sb.AppendLine($"  [{(ok ? "ok" : "warn")}] {text}");
            }

            Line(input.RoundTrip.ReadOk, "Pulse reads the file");
            Line(input.RoundTrip.Equal, "Pulse write is byte-identical");

            int expected = raw.Background.EntriesTable.End;
            bool sequential = true;
            foreach (RawEntry entry in raw.Background.Entries)
            {
                if (entry.Position != expected)
                    sequential = false;

                expected = Math.Max(expected, entry.End);
            }

            Line(sequential, "background entries are stored sequentially");

            foreach (RawBlock block in raw.Blocks)
            {
                expected = block.EntriesTable.End;
                sequential = true;
                foreach (RawEntry entry in block.Entries)
                {
                    if (entry.Position != expected)
                        sequential = false;

                    expected = Math.Max(expected, entry.End);
                }

                Line(sequential, $"block type={block.Type} index={block.Index} entries are stored sequentially");
                Line(block.PulseCursorAfterEntries == block.EntriesEnd,
                    $"block type={block.Type} index={block.Index} last entry is also the highest one");
                Line(block.Entries.All(e => e.FrameOffsetsAreSequential),
                    $"block type={block.Type} index={block.Index} frame groups are stored sequentially");
            }

            Line(raw.TrailingBytes == 0, $"no trailing bytes (found {raw.TrailingBytes})");

            List<string> offsetLike = new();
            foreach (RawOffsetTable table in raw.AllTables())
            {
                foreach ((string name, int value) in new[]
                         {
                             ("u1", table.Unknown1), ("u2", table.Unknown2), ("u3", table.Unknown3)
                         })
                {
                    if (value >= 16 && value < raw.Data.Length)
                        offsetLike.Add($"{table.Role}.{name}=0x{value:X} ({raw.DescribeValue(value)})");
                }
            }

            sb.AppendLine(offsetLike.Count == 0
                ? "  [info] no table unknown looks like an in-file offset"
                : "  [info] table unknowns that look like in-file offsets: " + string.Join("; ", offsetLike));
            sb.AppendLine();
        }

        private static string DescribeMatrixKind(byte[] matrix)
        {
            if (matrix == null)
                return "-";

            return MatrixInspector.IsTransform(matrix) ? "5xVector4" : "unknown";
        }

        private static string TypeName(int type)
        {
            return type switch
            {
                0 => "Fragment",
                1 => "Empty",
                3 => "Full",
                5 => "Extra",
                _ => "Unknown"
            };
        }

        private static string JoinWords(int[] words)
        {
            return string.Join(" ", words.Select(w => w.ToString("X8", Invariant)));
        }

        private static string YesNo(bool value)
        {
            return value ? "yes" : "no";
        }

        private static string ShortHash(byte[] data)
        {
            using System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create();
            byte[] hash = sha.ComputeHash(data);
            return Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
        }
    }
}
