using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Pulse.YkdProbe
{
    internal sealed class RawOffsetTable
    {
        public string Role;
        public int Position;
        public int Count;
        public int Unknown1;
        public int Unknown2;
        public int Unknown3;
        public int[] Offsets;
        public int PaddingBytes;
        public bool PaddingAllZero;
        public int End;
    }

    internal sealed class RawFrame
    {
        public int Position;
        public int Unknown1;
        public float Unknown2;
        public int Unknown3;
        public int Unknown4;
        public float Unknown5;
        public float Unknown6;
        public float X;
        public float Y;
    }

    internal sealed class RawFrames
    {
        public int Position;
        public int Unknown1;
        public int Unknown2;
        public int Count;
        public int Unknown3;
        public int[] Offsets;
        public int PaddingBytes;
        public bool PaddingAllZero;
        public int TableEnd;
        public RawFrame[] Frames;
        public int End;
        public bool OffsetsAreSequential;

        public int CalcSize => (4 + Count + PaddingBytes / 4) * 4 + Count * 32;
    }

    internal sealed class RawEntry
    {
        public int Position;
        public string Name;
        public bool NameHasNonAscii;
        public RawOffsetTable FramesTable;
        public RawFrames[] Frames;
        public int[] SequentialFrameOffsets;
        public bool FrameOffsetsAreSequential;
        public int End;
    }

    internal sealed class RawTail
    {
        public int Position;
        public string Kind = "<none>";
        public int Length;
        public int[] Words;
        public int End;
    }

    internal sealed class RawBlock
    {
        public int Position;
        public bool IsFirst;
        public uint Type;
        public uint Index;
        public uint AssociatedIndex;
        public uint Unknown;
        public byte[] Matrix;
        public RawOffsetTable EntriesTable;
        public RawEntry[] Entries;
        public int EntriesEnd;
        public int PulseCursorAfterEntries;
        public RawTail Tail;
        public int End;
    }

    internal sealed class RawResource
    {
        public int Position;
        public int Type;
        public int Index;
        public int Dummy2;
        public int Dummy3;
        public string Name;
        public int[] Words;
        public int End;
        public int PayloadSize;
    }

    internal sealed class RawYkd
    {
        public byte[] Data;
        public int Magic;
        public int Unknown1;
        public byte U2, U3, U4, U5;
        public int Dummy;
        public RawBlock Background;
        public RawOffsetTable BlockTable;
        public List<RawBlock> Blocks = new();
        public int ResourceTablePosition;
        public RawOffsetTable ResourceTable;
        public List<RawResource> Resources = new();
        public int End;
        public int TrailingBytes;

        private readonly Dictionary<int, string> _positions = new();

        public IEnumerable<RawOffsetTable> AllTables()
        {
            if (Background?.EntriesTable != null)
                yield return Background.EntriesTable;

            foreach (RawBlock block in Blocks)
            {
                if (block.EntriesTable != null)
                    yield return block.EntriesTable;

                foreach (RawEntry entry in block.Entries)
                    if (entry.FramesTable != null)
                        yield return entry.FramesTable;
            }

            if (BlockTable != null)
                yield return BlockTable;

            if (ResourceTable != null)
                yield return ResourceTable;
        }

        public void RegisterPosition(int position, string description)
        {
            if (!_positions.ContainsKey(position))
                _positions.Add(position, description);
        }

        public string DescribeValue(int value)
        {
            if (_positions.TryGetValue(value, out string description))
                return $"0x{value:X} -> {description}";

            if (value >= 16 && value < Data.Length)
                return $"0x{value:X} (inside file)";

            return value.ToString(CultureInfo.InvariantCulture);
        }
    }

    internal sealed class RawYkdParser
    {
        private const uint MagicNumber = 0x5F444B59;

        private readonly byte[] _data;
        private readonly RawYkd _result;

        private RawYkdParser(byte[] data)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _result = new RawYkd { Data = data };
        }

        public static RawYkd Parse(byte[] data)
        {
            return new RawYkdParser(data).ParseFile();
        }

        private RawYkd ParseFile()
        {
            if (_data.Length < 32)
                throw new FormatException($"The file is too small ({_data.Length} bytes).");

            _result.Magic = I32(0);
            if ((uint)_result.Magic != MagicNumber)
                throw new FormatException($"Bad magic: 0x{(uint)_result.Magic:X8}.");

            _result.Unknown1 = I32(4);
            _result.U2 = _data[8];
            _result.U3 = _data[9];
            _result.U4 = _data[10];
            _result.U5 = _data[11];
            _result.Dummy = I32(12);
            _result.RegisterPosition(0, "header");

            _result.Background = ReadBlock(16, true);
            _result.RegisterPosition(_result.Background.Position, "background block");

            int position = _result.Background.End;
            _result.BlockTable = ReadTable(ref position, "blocks");
            _result.RegisterPosition(_result.BlockTable.Position, "blocks table");

            _result.Blocks.Capacity = _result.BlockTable.Count;
            for (int i = 0; i < _result.BlockTable.Count; i++)
            {
                RawBlock block = ReadBlock(_result.BlockTable.Offsets[i], false);
                _result.Blocks.Add(block);
                _result.RegisterPosition(block.Position, $"block[{i}]");
            }

            int blockEnds = _result.BlockTable.End;
            if (_result.Background != null)
                blockEnds = Math.Max(blockEnds, _result.Background.End);
            foreach (RawBlock block in _result.Blocks)
                blockEnds = Math.Max(blockEnds, block.End);

            position = blockEnds;
            _result.ResourceTablePosition = position;
            _result.ResourceTable = ReadTable(ref position, "resources");
            _result.RegisterPosition(_result.ResourceTable.Position, "resources table");

            _result.Resources.Capacity = _result.ResourceTable.Count;
            for (int i = 0; i < _result.ResourceTable.Count; i++)
            {
                RawResource resource = ReadResource(_result.ResourceTable.Offsets[i]);
                _result.Resources.Add(resource);
                _result.RegisterPosition(resource.Position, $"resource[{i}]");
            }

            int end = _result.ResourceTable.End;
            foreach (RawResource resource in _result.Resources)
                end = Math.Max(end, resource.End);

            _result.End = end;
            _result.TrailingBytes = _data.Length - end;
            return _result;
        }

        private RawOffsetTable ReadTable(ref int position, string role)
        {
            RawOffsetTable table = new() { Role = role, Position = position };

            table.Count = I32(position);
            table.Unknown1 = I32(position + 4);
            table.Unknown2 = I32(position + 8);
            table.Unknown3 = I32(position + 12);

            int available = _data.Length - position - 16;
            if (table.Count < 0 || table.Count > available / 4)
                throw new FormatException($"{role}: invalid count {table.Count} at 0x{position:X}.");

            int offsetsStart = position + 16;
            table.Offsets = new int[table.Count];
            for (int i = 0; i < table.Count; i++)
            {
                int offset = I32(offsetsStart + i * 4);
                if (offset <= 0 || offset >= _data.Length)
                    throw new FormatException($"{role}: offset[{i}] 0x{offset:X} is outside the file.");

                table.Offsets[i] = offset;
            }

            int paddingWords = (4 - table.Count % 4) % 4;
            table.PaddingBytes = paddingWords * 4;
            table.PaddingAllZero = AreZero(offsetsStart + table.Count * 4, table.PaddingBytes);
            table.End = offsetsStart + (table.Count + paddingWords) * 4;

            if (table.End > _data.Length)
                throw new FormatException($"{role}: table ends outside the file.");

            position = table.End;
            return table;
        }

        private RawBlock ReadBlock(int position, bool isFirst)
        {
            RawBlock block = new() { Position = position, IsFirst = isFirst };

            block.Type = U32(position);
            block.Index = U32(position + 4);
            block.AssociatedIndex = U32(position + 8);
            block.Unknown = U32(position + 12);

            block.Matrix = new byte[80];
            Buffer.BlockCopy(_data, position + 16, block.Matrix, 0, block.Matrix.Length);

            int cursor = position + 16 + block.Matrix.Length;
            block.EntriesTable = ReadTable(ref cursor, "entries");
            _result.RegisterPosition(block.EntriesTable.Position, $"{DescribeBlock(block)} entries table");

            RawEntry[] entries = new RawEntry[block.EntriesTable.Count];
            int maxEnd = block.EntriesTable.End;
            int lastOffsetEnd = block.EntriesTable.End;

            for (int i = 0; i < entries.Length; i++)
            {
                RawEntry entry = ReadEntry(block.EntriesTable.Offsets[i]);
                entries[i] = entry;
                maxEnd = Math.Max(maxEnd, entry.End);
                lastOffsetEnd = entry.End;
            }

            block.Entries = entries;
            block.EntriesEnd = maxEnd;
            block.PulseCursorAfterEntries = lastOffsetEnd;

            int tailPosition = Math.Max(maxEnd, lastOffsetEnd);
            block.Tail = ReadTail(tailPosition, block.Type, isFirst);
            block.End = Math.Max(tailPosition, block.Tail.End);

            return block;
        }

        private static string DescribeBlock(RawBlock block)
        {
            return block.IsFirst ? "background" : $"block type={block.Type} index={block.Index}";
        }

        private RawEntry ReadEntry(int position)
        {
            RawEntry entry = new() { Position = position };
            entry.Name = ReadName(position, 16, out entry.NameHasNonAscii);
            _result.RegisterPosition(position, $"entry \"{entry.Name}\"");

            int cursor = position + 16;
            entry.FramesTable = ReadTable(ref cursor, "frames");
            _result.RegisterPosition(entry.FramesTable.Position, $"entry \"{entry.Name}\" frames table");

            entry.Frames = new RawFrames[entry.FramesTable.Count];
            int maxEnd = entry.FramesTable.End;
            for (int i = 0; i < entry.Frames.Length; i++)
            {
                entry.Frames[i] = ReadFrames(entry.FramesTable.Offsets[i]);
                maxEnd = Math.Max(maxEnd, entry.Frames[i].End);
            }

            entry.SequentialFrameOffsets = new int[entry.Frames.Length];
            int sequential = entry.FramesTable.End;
            bool sequentialMatch = true;
            for (int i = 0; i < entry.Frames.Length; i++)
            {
                entry.SequentialFrameOffsets[i] = sequential;
                if (sequential != entry.FramesTable.Offsets[i])
                    sequentialMatch = false;

                sequential += entry.Frames[i].CalcSize;
            }

            entry.FrameOffsetsAreSequential = sequentialMatch;
            entry.End = maxEnd;
            return entry;
        }

        private RawFrames ReadFrames(int position)
        {
            RawFrames frames = new() { Position = position };

            frames.Unknown1 = I32(position);
            frames.Unknown2 = I32(position + 4);
            frames.Count = I32(position + 8);
            frames.Unknown3 = I32(position + 12);

            int available = _data.Length - position - 16;
            if (frames.Count < 0 || frames.Count > available / 4)
                throw new FormatException($"frames: invalid count {frames.Count} at 0x{position:X}.");

            int offsetsStart = position + 16;
            frames.Offsets = new int[frames.Count];
            for (int i = 0; i < frames.Count; i++)
            {
                int offset = I32(offsetsStart + i * 4);
                if (offset <= 0 || offset >= _data.Length)
                    throw new FormatException($"frames: offset[{i}] 0x{offset:X} is outside the file.");

                frames.Offsets[i] = offset;
            }

            int paddingWords = (4 - frames.Count % 4) % 4;
            frames.PaddingBytes = paddingWords * 4;
            frames.PaddingAllZero = AreZero(offsetsStart + frames.Count * 4, frames.PaddingBytes);
            frames.TableEnd = offsetsStart + (frames.Count + paddingWords) * 4;

            if (frames.TableEnd > _data.Length)
                throw new FormatException("frames: table ends outside the file.");

            frames.Frames = new RawFrame[frames.Count];
            int maxEnd = frames.TableEnd;
            bool sequential = true;

            for (int i = 0; i < frames.Frames.Length; i++)
            {
                if (frames.TableEnd + i * 32 != frames.Offsets[i])
                    sequential = false;

                RawFrame frame = ReadFrame(frames.Offsets[i]);
                frames.Frames[i] = frame;
                maxEnd = Math.Max(maxEnd, frame.Position + 32);
            }

            frames.OffsetsAreSequential = sequential;
            frames.End = maxEnd;
            return frames;
        }

        private RawFrame ReadFrame(int position)
        {
            return new RawFrame
            {
                Position = position,
                Unknown1 = I32(position),
                Unknown2 = F32(position + 4),
                Unknown3 = I32(position + 8),
                Unknown4 = I32(position + 12),
                Unknown5 = F32(position + 16),
                Unknown6 = F32(position + 20),
                X = F32(position + 24),
                Y = F32(position + 28)
            };
        }

        private RawTail ReadTail(int position, uint type, bool isFirst)
        {
            RawTail tail = new() { Position = position, End = position };
            if (isFirst)
                return tail;

            switch (type)
            {
                case 0:
                    tail.Kind = "type0 (16 bytes)";
                    tail.Length = 16;
                    tail.Words = ReadWords(position, 4);
                    tail.End = position + 16;
                    break;
                case 4:
                {
                    int count = I32(position);
                    if (count < 0 || count > (_data.Length - position - 16) / 16)
                        throw new FormatException($"type4 tail: invalid count {count} at 0x{position:X}.");

                    tail.Kind = $"type4 ({count} tails)";
                    tail.Length = 16 + count * 16;
                    tail.Words = ReadWords(position, 4 + count * 4);
                    tail.End = position + tail.Length;
                    break;
                }
                case 5:
                case 6:
                    tail.Kind = $"type{type} (48 bytes)";
                    tail.Length = 48;
                    tail.Words = ReadWords(position, 12);
                    tail.End = position + 48;
                    break;
            }

            return tail;
        }

        private RawResource ReadResource(int position)
        {
            RawResource resource = new() { Position = position };
            resource.Type = I32(position);
            resource.Index = I32(position + 4);
            resource.Dummy2 = I32(position + 8);
            resource.Dummy3 = I32(position + 12);
            resource.Name = ReadName(position + 16, 16, out _);

            resource.PayloadSize = resource.Type switch
            {
                0 => 48, // Fragment
                1 => 0,  // Empty
                3 => 48, // Full
                5 => 64, // Extra
                _ => throw new FormatException($"resource: unknown type {resource.Type} at 0x{position:X}.")
            };

            resource.Words = ReadWords(position + 32, resource.PayloadSize / 4);
            resource.End = position + 32 + resource.PayloadSize;
            if (resource.End > _data.Length)
                throw new FormatException($"resource at 0x{position:X} ends outside the file.");

            return resource;
        }

        private int[] ReadWords(int position, int count)
        {
            int[] words = new int[count];
            for (int i = 0; i < count; i++)
                words[i] = I32(position + i * 4);

            return words;
        }

        private string ReadName(int position, int size, out bool hasNonAscii)
        {
            hasNonAscii = false;
            int length = 0;
            while (length < size && _data[position + length] != 0)
            {
                if (_data[position + length] >= 0x80)
                    hasNonAscii = true;

                length++;
            }

            return Encoding.Latin1.GetString(_data, position, length);
        }

        private bool AreZero(int position, int length)
        {
            for (int i = 0; i < length; i++)
                if (_data[position + i] != 0)
                    return false;

            return true;
        }

        private int I32(int position)
        {
            return BitConverter.ToInt32(_data, position);
        }

        private uint U32(int position)
        {
            return BitConverter.ToUInt32(_data, position);
        }

        private float F32(int position)
        {
            return BitConverter.ToSingle(_data, position);
        }
    }
}
