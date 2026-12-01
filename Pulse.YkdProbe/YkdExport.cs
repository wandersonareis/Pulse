using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Pulse.YkdProbe
{
    internal static class YkdExport
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public const string BlocksHeader =
            "package\tfile\tblockIndex\tisBackground\ttype\tindex\tassoc\tunknown\tentryCount\ttailKind\t" +
            "m0\tm1\tm2\tm3\tm4\tm5\tm6\tm7\tm8\tm9\tm10\tm11\tm12\tm13\tm14\tm15\tm16\tm17\tm18\tm19";

        public const string FramesHeader =
            "package\tfile\tblockIndex\tentryIndex\tentryName\tgroupIndex\tgroups\tsourceCount\tgroupU1\tgroupU2\tgroupU3\t" +
            "frameIndex\tu1\tu2\tu3\tu4\tu5\tu6\tx\ty";

        public const string ResourcesHeader =
            "package\tfile\tresourceIndex\ttype\tindex\tname\ttexture\t" +
            "w0\tw1\tw2\tw3\tw4\tw5\tw6\tw7\tw8\tw9\tw10\tw11\tw12\tw13\tw14\tw15";

        public const string TailsHeader =
            "package\tfile\tblockIndex\ttype\ttailKind\ttailIndex\tw0\tw1\tw2\tw3";

        public static void WriteBlocks(StreamWriter output, YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            WriteBlock(output, input, raw.Background, -1, true);
            for (int i = 0; i < raw.Blocks.Count; i++)
                WriteBlock(output, input, raw.Blocks[i], i, false);
        }

        private static void WriteBlock(StreamWriter output, YkdReportInput input, RawBlock block, int index, bool isBackground)
        {
            float[] floats = new float[20];
            for (int i = 0; i < floats.Length; i++)
                floats[i] = BitConverter.ToSingle(block.Matrix, i * 4);

            StringBuilder line = new();
            line.Append(input.Package).Append('\t')
                .Append(input.EntryName).Append('\t')
                .Append(index.ToString(Invariant)).Append('\t')
                .Append(isBackground ? "1" : "0").Append('\t')
                .Append(block.Type.ToString(Invariant)).Append('\t')
                .Append(block.Index.ToString(Invariant)).Append('\t')
                .Append(block.AssociatedIndex.ToString(Invariant)).Append('\t')
                .Append(block.Unknown.ToString(Invariant)).Append('\t')
                .Append(block.Entries.Length.ToString(Invariant)).Append('\t')
                .Append(block.Tail.Kind);

            foreach (float value in floats)
                line.Append('\t').Append(value.ToString("R", Invariant));

            output.WriteLine(line.ToString());
        }

        public static void WriteFrames(StreamWriter output, YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            WriteBlockFrames(output, input, raw.Blocks, -1);
            for (int i = 0; i < raw.Blocks.Count; i++)
                WriteBlockFrames(output, input, new[] { raw.Blocks[i] }, i);
        }

        private static void WriteBlockFrames(StreamWriter output, YkdReportInput input, System.Collections.Generic.IEnumerable<RawBlock> blocks, int blockIndex)
        {
            foreach (RawBlock block in blocks)
            {
                for (int entryIndex = 0; entryIndex < block.Entries.Length; entryIndex++)
                {
                    RawEntry entry = block.Entries[entryIndex];
                    for (int groupIndex = 0; groupIndex < entry.Frames.Length; groupIndex++)
                    {
                        RawFrames group = entry.Frames[groupIndex];
                        for (int frameIndex = 0; frameIndex < group.Frames.Length; frameIndex++)
                        {
                            RawFrame frame = group.Frames[frameIndex];
                            output.WriteLine(string.Join('\t',
                                input.Package,
                                input.EntryName,
                                blockIndex.ToString(Invariant),
                                entryIndex.ToString(Invariant),
                                Safe(entry.Name),
                                groupIndex.ToString(Invariant),
                                entry.Frames.Length.ToString(Invariant),
                                group.Count.ToString(Invariant),
                                group.Unknown1.ToString(Invariant),
                                group.Unknown2.ToString(Invariant),
                                group.Unknown3.ToString(Invariant),
                                frameIndex.ToString(Invariant),
                                frame.Unknown1.ToString(Invariant),
                                Value(frame.Unknown2),
                                frame.Unknown3.ToString(Invariant),
                                frame.Unknown4.ToString(Invariant),
                                Value(frame.Unknown5),
                                Value(frame.Unknown6),
                                Value(frame.X),
                                Value(frame.Y)));
                        }
                    }
                }
            }
        }

        public static void WriteResources(StreamWriter output, YkdReportInput input)
        {            for (int i = 0; i < input.Raw.Resources.Count; i++)
            {
                RawResource resource = input.Raw.Resources[i];
                StringBuilder line = new();
                line.Append(input.Package).Append('\t')
                    .Append(input.EntryName).Append('\t')
                    .Append(i.ToString(Invariant)).Append('\t')
                    .Append(resource.Type.ToString(Invariant)).Append('\t')
                    .Append(resource.Index.ToString(Invariant)).Append('\t')
                    .Append(Safe(resource.Name)).Append('\t')
                    .Append(input.TextureNames.Contains(resource.Name) ? "1" : "0");

                for (int w = 0; w < 16; w++)
                    line.Append('\t').Append(w < resource.Words.Length ? resource.Words[w].ToString(Invariant) : string.Empty);

                output.WriteLine(line.ToString());
            }
        }

        public static void WriteTails(StreamWriter output, YkdReportInput input)
        {
            RawYkd raw = input.Raw;
            WriteBlockTails(output, input, raw.Background, -1, true);
            for (int i = 0; i < raw.Blocks.Count; i++)
                WriteBlockTails(output, input, raw.Blocks[i], i, false);
        }

        private static void WriteBlockTails(StreamWriter output, YkdReportInput input, RawBlock block, int blockIndex, bool isBackground)
        {
            int[] words = block.Tail.Words;
            if (words == null || words.Length < 4)
                return;

            switch (block.Type)
            {
                case 0:
                    WriteTailRow(output, input, blockIndex, block.Type, block.Tail.Kind, 0, words, 0);
                    break;
                case 4:
                {
                    WriteTailRow(output, input, blockIndex, block.Type, block.Tail.Kind + " header", -1, words, 0);
                    int count = words[0];
                    for (int i = 0; i < count; i++)
                        WriteTailRow(output, input, blockIndex, block.Type, block.Tail.Kind, i, words, 4 + i * 4);
                    break;
                }
                case 5:
                case 6:
                    for (int i = 0; i < 3; i++)
                        WriteTailRow(output, input, blockIndex, block.Type, block.Tail.Kind, i, words, i * 4);
                    break;
            }
        }

        private static void WriteTailRow(StreamWriter output, YkdReportInput input, int blockIndex, uint type,
            string kind, int tailIndex, int[] words, int offset)
        {
            if (offset + 4 > words.Length)
                return;

            output.WriteLine(string.Join('\t',
                input.Package,
                input.EntryName,
                blockIndex.ToString(Invariant),
                type.ToString(Invariant),
                kind,
                tailIndex.ToString(Invariant),
                words[offset].ToString(Invariant),
                words[offset + 1].ToString(Invariant),
                words[offset + 2].ToString(Invariant),
                words[offset + 3].ToString(Invariant)));
        }

        private static string Value(float value)
        {
            return value.ToString("R", Invariant);
        }

        private static string Safe(string value)
        {
            return string.IsNullOrEmpty(value)
                ? string.Empty
                : value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
