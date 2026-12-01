using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Pulse.Core;
using Pulse.FS;

namespace Pulse.YkdProbe
{
    internal static class Program
    {
        private const uint YkdMagic = 0x5F444B59;

        private static int Main(string[] args)
        {
            try
            {
                return Run(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static int Run(string[] args)
        {
            Options options = Options.Parse(args);
            if (options.ShowHelp)
            {
                Options.PrintHelp();
                return 0;
            }

            Directory.CreateDirectory(options.OutputDirectory);
            string detailsDirectory = Path.Combine(options.OutputDirectory, "details");
            string extractedDirectory = Path.Combine(options.OutputDirectory, "extracted");
            Directory.CreateDirectory(detailsDirectory);
            if (options.Extract)
                Directory.CreateDirectory(extractedDirectory);

            if (!string.IsNullOrEmpty(options.WpdPath))
                return AnalyzeStandaloneWpd(options, detailsDirectory, extractedDirectory);

            string listingPath = ResolveListingPath(options);
            string binaryPath = GetBinaryPath(listingPath);
            Console.WriteLine($"listing: {listingPath}");
            Console.WriteLine($"binary : {binaryPath}");

            ArchiveAccessor accessor = new(binaryPath, listingPath);
            ArchiveListing listing = ArchiveListingReaderV1.Read(accessor, null, null);
            Console.WriteLine($"entries: {listing.Count}");

            if (!string.IsNullOrEmpty(options.ExtractEntry))
            {
                ArchiveEntry entry = listing.FirstOrDefault(e =>
                    string.Equals(e.Name, options.ExtractEntry, StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                    throw new FileNotFoundException($"Entry not found: {options.ExtractEntry}");

                Directory.CreateDirectory(options.OutputDirectory);
                string target = Path.Combine(options.OutputDirectory, Path.GetFileName(entry.Name));
                using Stream input = accessor.ExtractBinary(entry);
                using FileStream output = File.Create(target);
                input.CopyTo(output);

                Console.WriteLine($"extracted: {target} (offset=0x{entry.Offset:X}, size={entry.Size}, uncompressed={entry.UncompressedSize})");
                return 0;
            }

            if (!string.IsNullOrEmpty(options.ListEntries))
            {
                foreach (ArchiveEntry entry in listing.Where(e =>
                             e.Name.IndexOf(options.ListEntries, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    Console.WriteLine($"0x{entry.Offset:X8}\t{entry.Size}\t{entry.UncompressedSize}\t{entry.Name}");
                }

                return 0;
            }

            List<PackagePair> packages = FindPackages(listing, options.Filter);
            Console.WriteLine($"packages: {packages.Count}");

            string summaryPath = Path.Combine(options.OutputDirectory, "summary.tsv");
            string reportPath = Path.Combine(options.OutputDirectory, "report.txt");
            string errorsPath = Path.Combine(options.OutputDirectory, "errors.txt");

            using StreamWriter summary = new(summaryPath, false, new UTF8Encoding(false));
            using StreamWriter report = new(reportPath, false, new UTF8Encoding(false));
            using StreamWriter errors = new(errorsPath, false, new UTF8Encoding(false));
            using StreamWriter blocksCsv = new(Path.Combine(options.OutputDirectory, "blocks.tsv"), false, new UTF8Encoding(false));
            using StreamWriter framesCsv = new(Path.Combine(options.OutputDirectory, "frames.tsv"), false, new UTF8Encoding(false));
            using StreamWriter resourcesCsv = new(Path.Combine(options.OutputDirectory, "resources.tsv"), false, new UTF8Encoding(false));
            using StreamWriter tailsCsv = new(Path.Combine(options.OutputDirectory, "tails.tsv"), false, new UTF8Encoding(false));

            summary.WriteLine(YkdReport.SummaryHeader());
            blocksCsv.WriteLine(YkdExport.BlocksHeader);
            framesCsv.WriteLine(YkdExport.FramesHeader);
            resourcesCsv.WriteLine(YkdExport.ResourcesHeader);
            tailsCsv.WriteLine(YkdExport.TailsHeader);

            int packagesAnalyzed = 0;
            int filesAnalyzed = 0;
            int filesFailed = 0;

            Dictionary<string, HashSet<string>> textureIndex = new(StringComparer.Ordinal);
            List<(string Package, string File, string Name)> missingResources = new();

            int grsIndexed = 0;
            foreach (ArchiveEntry grs in listing.Where(e => e.Name.EndsWith(".grs", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    using Stream grsStream = accessor.ExtractBinary(grs);
                    WpdHeader grsHeader = grsStream.ReadContent<WpdHeader>();
                    foreach (WpdEntry entry in grsHeader.Entries)
                    {
                        if (!IsTextureExtension(entry.Extension))
                            continue;

                        AddTextureOwner(textureIndex, entry.NameWithoutExtension, grs.Name);
                    }

                    grsIndexed++;
                }
                catch (Exception ex)
                {
                    errors.WriteLine($"{grs.Name}: could not index textures: {ex.Message}");
                }
            }

            Console.WriteLine($"grs indexed: {grsIndexed}, texture names: {textureIndex.Count}");

            foreach (PackagePair package in packages)
            {
                if (packagesAnalyzed >= options.MaxPackages)
                    break;

                try
                {
                    ImgbArchiveAccessor packageAccessor = new(listing, package.Headers, package.Content);
                    WpdArchiveListing wpdListing = WpdArchiveListingReader.Read(packageAccessor);

                    HashSet<string> textureNames = new(wpdListing
                        .Where(e => string.Equals(e.Extension, "txbh", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(e.Extension, "vtex", StringComparison.OrdinalIgnoreCase))
                        .Select(e => e.NameWithoutExtension), StringComparer.Ordinal);

                    foreach (string textureName in textureNames)
                        AddTextureOwner(textureIndex, textureName, package.BaseName);

                    List<WpdEntry> ykdEntries = wpdListing
                        .Where(e => string.Equals(e.Extension, "ykd", StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    if (ykdEntries.Count == 0)
                        continue;

                    packagesAnalyzed++;
                    Console.WriteLine($"[{packagesAnalyzed}] {package.BaseName}: {ykdEntries.Count} ykd, {wpdListing.Count} entries");

                    byte[] headers = ReadAll(packageAccessor.ExtractHeaders());
                    byte[] content = null;

                    int inPackage = 0;
                    foreach (WpdEntry entry in ykdEntries)
                    {
                        if (inPackage >= options.MaxFilesPerPackage)
                            break;

                        inPackage++;
                        byte[] data = ExtractYkd(headers, ref content, packageAccessor, entry);
                        if (data == null)
                        {
                            errors.WriteLine($"{package.BaseName} :: {entry.Name}: entry is outside its container");
                            filesFailed++;
                            continue;
                        }

                        if (options.Extract)
                        {
                            string extracted = Path.Combine(extractedDirectory,
                                SafeName(package.BaseName + "__" + entry.Name + ".ykd"));
                            File.WriteAllBytes(extracted, data);
                        }

                        RawYkd raw;
                        try
                        {
                            raw = RawYkdParser.Parse(data);
                        }
                        catch (Exception ex)
                        {
                            errors.WriteLine($"{package.BaseName} :: {entry.Name}: raw parse failed: {ex.Message}");
                            filesFailed++;
                            continue;
                        }

                        RoundTripResult roundTrip = PulseRoundTrip.Check(data);
                        YkdReportInput input = new()
                        {
                            Package = package.BaseName,
                            EntryName = entry.Name,
                            Data = data,
                            Raw = raw,
                            RoundTrip = roundTrip,
                            TextureNames = textureNames,
                            MaxFrames = options.MaxFrames
                        };

                        filesAnalyzed++;
                        string detail = YkdReport.Detail(input);
                        File.WriteAllText(Path.Combine(detailsDirectory,
                            SafeName(package.BaseName + "__" + entry.Name + ".txt")), detail, new UTF8Encoding(false));

                        foreach (RawResource resource in raw.Resources)
                        {
                            if (!textureNames.Contains(resource.Name))
                                missingResources.Add((package.BaseName, entry.Name, resource.Name));
                        }

                        summary.WriteLine(YkdReport.SummaryLine(input));

                        YkdExport.WriteBlocks(blocksCsv, input);
                        YkdExport.WriteFrames(framesCsv, input);
                        YkdExport.WriteResources(resourcesCsv, input);
                        YkdExport.WriteTails(tailsCsv, input);

                        if (inPackage <= options.DetailsPerPackage)
                        {
                            report.WriteLine(detail);
                            report.WriteLine();
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.WriteLine($"{package.BaseName}: package failed: {ex.GetType().Name}: {ex.Message}");
                    Console.WriteLine($"  ! {package.BaseName}: {ex.GetType().Name}: {ex.Message}");
                }
            }

            Console.WriteLine();
            Console.WriteLine($"packages analyzed: {packagesAnalyzed}");
            Console.WriteLine($"ykd analyzed     : {filesAnalyzed} (failed: {filesFailed})");
            Console.WriteLine($"output           : {options.OutputDirectory}");
            Console.WriteLine($"  summary        : {summaryPath}");
            Console.WriteLine($"  report         : {reportPath}");
            Console.WriteLine($"  errors         : {errorsPath}");
            Console.WriteLine($"  details        : {detailsDirectory}");

            WriteTextureMaps(options.OutputDirectory, textureIndex, missingResources);

            return filesAnalyzed > 0 ? 0 : 2;
        }

        private static int AnalyzeStandaloneWpd(Options options, string detailsDirectory, string extractedDirectory)
        {
            byte[] file = File.ReadAllBytes(options.WpdPath);
            if (file.Length < 16 || file[0] != (byte)'W' || file[1] != (byte)'P' || file[2] != (byte)'D')
            {
                Console.Error.WriteLine("Not a WPD file (missing WPD magic).");
                return 1;
            }

            using MemoryStream input = new(file, false);

            WpdHeader header;
            try
            {
                header = input.ReadContent<WpdHeader>();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Not a WPD file: {ex.Message}");
                return 1;
            }

            Console.WriteLine($"file   : {options.WpdPath}");
            Console.WriteLine($"bytes  : {file.Length}");
            Console.WriteLine($"entries: {header.Count}");

            foreach (WpdEntry entry in header.Entries)
                Console.WriteLine($"  {entry.Index,3} {entry.Name,-24} offset=0x{entry.Offset:X8} length={entry.Length}");

            HashSet<string> textureNames = new(header.Entries
                .Where(e => string.Equals(e.Extension, "txbh", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(e.Extension, "vtex", StringComparison.OrdinalIgnoreCase))
                .Select(e => e.NameWithoutExtension), StringComparer.Ordinal);

            Directory.CreateDirectory(detailsDirectory);
            if (options.Extract)
                Directory.CreateDirectory(extractedDirectory);

            int analyzed = 0;
            foreach (WpdEntry entry in header.Entries)
            {
                if (!string.Equals(entry.Extension, "ykd", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (entry.Offset < 0 || entry.Length < 0 || entry.Offset + entry.Length > file.Length)
                {
                    Console.WriteLine($"  {entry.Name}: outside the file");
                    continue;
                }

                byte[] data = new byte[entry.Length];
                Buffer.BlockCopy(file, entry.Offset, data, 0, data.Length);

                if (options.Extract)
                    File.WriteAllBytes(Path.Combine(extractedDirectory, SafeName(entry.Name + ".ykd")), data);

                RawYkd raw;
                try
                {
                    raw = RawYkdParser.Parse(data);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  {entry.Name}: parse failed: {ex.Message}");
                    continue;
                }

                RoundTripResult roundTrip = PulseRoundTrip.Check(data);
                YkdReportInput reportInput = new()
                {
                    Package = options.WpdPath,
                    EntryName = entry.Name,
                    Data = data,
                    Raw = raw,
                    RoundTrip = roundTrip,
                    TextureNames = textureNames,
                    MaxFrames = options.MaxFrames
                };

                string detail = YkdReport.Detail(reportInput);
                File.WriteAllText(Path.Combine(detailsDirectory, SafeName(entry.Name + ".txt")), detail, new UTF8Encoding(false));
                Console.WriteLine($"  {entry.Name}: {data.Length} bytes, blocks={raw.Blocks.Count}, " +
                                  $"entries={raw.Blocks.Sum(b => b.Entries.Length)}, resources={raw.Resources.Count}, " +
                                  $"pulse={(roundTrip.Equal ? "identical" : roundTrip.Summary)}");
                analyzed++;
            }

            Console.WriteLine($"ykd analyzed: {analyzed}");
            return analyzed > 0 ? 0 : 2;
        }

        private static bool IsTextureExtension(string extension)
        {
            return string.Equals(extension, "txbh", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(extension, "vtex", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(extension, "dds", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddTextureOwner(Dictionary<string, HashSet<string>> index, string name, string owner)
        {
            if (string.IsNullOrEmpty(name))
                return;

            if (!index.TryGetValue(name, out HashSet<string> owners))
            {
                owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                index.Add(name, owners);
            }

            owners.Add(owner);
        }

        private static void WriteTextureMaps(string outputDirectory,
            Dictionary<string, HashSet<string>> textureIndex,
            List<(string Package, string File, string Name)> missingResources)
        {
            string indexHeader = "name\tpackages";
            string indexPath = Path.Combine(outputDirectory, "texture-index.tsv");
            using (StreamWriter output = new(indexPath, false, new UTF8Encoding(false)))
            {
                output.WriteLine(indexHeader);
                foreach ((string name, HashSet<string> owners) in textureIndex.OrderBy(p => p.Key, StringComparer.Ordinal))
                    output.WriteLine(name + "\t" + string.Join(",", owners.OrderBy(o => o, StringComparer.OrdinalIgnoreCase)));
            }

            string missingPath = Path.Combine(outputDirectory, "missing-textures.tsv");
            using (StreamWriter output = new(missingPath, false, new UTF8Encoding(false)))
            {
                output.WriteLine("package\tfile\tname\tresolved-packages\tcase-insensitive-resolved-packages");
                foreach ((string package, string file, string name) in missingResources
                             .OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    string resolved = textureIndex.TryGetValue(name, out HashSet<string> owners)
                        ? string.Join(",", owners.OrderBy(o => o, StringComparer.OrdinalIgnoreCase))
                        : "-";

                    string resolvedIgnoreCase = string.Join(",",
                        textureIndex.Where(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase))
                            .SelectMany(p => p.Value)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(o => o, StringComparer.OrdinalIgnoreCase));

                    output.WriteLine($"{package}\t{file}\t{name}\t{resolved}\t{(resolvedIgnoreCase.Length == 0 ? "-" : resolvedIgnoreCase)}");
                }
            }

            Console.WriteLine($"  texture index  : {indexPath}");
            Console.WriteLine($"  missing textures: {missingPath}");
        }

        private static byte[] ExtractYkd(byte[] headers, ref byte[] content, ImgbArchiveAccessor accessor, WpdEntry entry)
        {
            if (HasMagic(headers, entry.Offset))
                return Slice(headers, entry.Offset, entry.Length);

            if (content == null)
                content = ReadAll(accessor.ExtractContent());

            if (HasMagic(content, entry.Offset))
                return Slice(content, entry.Offset, entry.Length);

            return null;
        }

        private static bool HasMagic(byte[] data, int offset)
        {
            return offset >= 0 && offset + 4 <= data.Length && BitConverter.ToUInt32(data, offset) == YkdMagic;
        }

        private static byte[] Slice(byte[] data, int offset, int length)
        {
            if (offset < 0 || length < 0 || offset + length > data.Length)
                return null;

            byte[] result = new byte[length];
            Buffer.BlockCopy(data, offset, result, 0, length);
            return result;
        }

        private static byte[] ReadAll(Stream stream)
        {
            using (stream)
            using (MemoryStream ms = new())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static string SafeName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new(name.Length);
            foreach (char c in name)
                sb.Append(invalid.Contains(c) ? '_' : c);

            return sb.ToString();
        }

        private static string ResolveListingPath(Options options)
        {
            if (!string.IsNullOrEmpty(options.ListingPath))
                return options.ListingPath;

            string whiteData = options.GameRoot;
            string nested = Path.Combine(whiteData, "white_data");
            if (Directory.Exists(nested))
                whiteData = nested;

            string sys = Path.Combine(whiteData, "sys");
            foreach (string name in new[] { "filelistu.win32.bin", "filelistc.win32.bin" })
            {
                string path = Path.Combine(sys, name);
                if (File.Exists(path))
                    return path;
            }

            throw new FileNotFoundException(
                $"Could not find filelistu/filelistc inside '{sys}'. Use --game or --listing.");
        }

        private static string GetBinaryPath(string listingPath)
        {
            string directory = Path.GetDirectoryName(listingPath) ?? string.Empty;
            string name = Path.GetFileName(listingPath);
            string binary = Path.Combine(directory, name.Replace("filelist", "white_img", StringComparison.OrdinalIgnoreCase));
            if (!File.Exists(binary))
                throw new FileNotFoundException($"Could not find the binary file '{binary}'.");

            return binary;
        }

        private static List<PackagePair> FindPackages(ArchiveListing listing, string filter)
        {
            Dictionary<string, ArchiveEntry> headers = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, ArchiveEntry> contents = new(StringComparer.OrdinalIgnoreCase);

            foreach (ArchiveEntry entry in listing)
            {
                string baseName;
                if (entry.Name.EndsWith(".win32.xgr", StringComparison.OrdinalIgnoreCase))
                {
                    baseName = entry.Name[..^".win32.xgr".Length];
                    headers.TryAdd(baseName, entry);
                }
                else if (entry.Name.EndsWith(".win32.imgb", StringComparison.OrdinalIgnoreCase))
                {
                    baseName = entry.Name[..^".win32.imgb".Length];
                    contents.TryAdd(baseName, entry);
                }
            }

            List<PackagePair> result = new();
            foreach ((string baseName, ArchiveEntry header) in headers)
            {
                if (!contents.TryGetValue(baseName, out ArchiveEntry content))
                    continue;

                if (!string.IsNullOrEmpty(filter) &&
                    baseName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                result.Add(new PackagePair(baseName, header, content));
            }

            result.Sort((a, b) => string.Compare(a.BaseName, b.BaseName, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        private sealed class PackagePair
        {
            public readonly string BaseName;
            public readonly ArchiveEntry Headers;
            public readonly ArchiveEntry Content;

            public PackagePair(string baseName, ArchiveEntry headers, ArchiveEntry content)
            {
                BaseName = baseName;
                Headers = headers;
                Content = content;
            }
        }

        private sealed class Options
        {
            public string GameRoot;
            public string ListingPath;
            public string ExtractEntry;
            public string ListEntries;
            public string WpdPath;
            public string Filter = "gui/";
            public string OutputDirectory = Path.Combine(Path.GetTempPath(), "pulse-ykd-probe");
            public int MaxPackages = int.MaxValue;
            public int MaxFilesPerPackage = int.MaxValue;
            public int DetailsPerPackage = 3;
            public int MaxFrames = 24;
            public bool Extract;
            public bool ShowHelp;

            public static Options Parse(string[] args)
            {
                Options options = new();
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    switch (arg)
                    {
                        case "--game":
                            options.GameRoot = RequireValue(args, ref i, arg);
                            break;
                        case "--listing":
                            options.ListingPath = RequireValue(args, ref i, arg);
                            break;
                        case "--filter":
                            options.Filter = RequireValue(args, ref i, arg);
                            break;
                        case "--all":
                            options.Filter = null;
                            break;
                        case "--out":
                            options.OutputDirectory = RequireValue(args, ref i, arg);
                            break;
                        case "--max-packages":
                            options.MaxPackages = int.Parse(RequireValue(args, ref i, arg));
                            break;
                        case "--max-files":
                            options.MaxFilesPerPackage = int.Parse(RequireValue(args, ref i, arg));
                            break;
                        case "--details":
                            options.DetailsPerPackage = int.Parse(RequireValue(args, ref i, arg));
                            break;
                        case "--max-frames":
                            options.MaxFrames = int.Parse(RequireValue(args, ref i, arg));
                            break;
                        case "--extract":
                            options.Extract = true;
                            break;
                        case "--extract-entry":
                            options.ExtractEntry = RequireValue(args, ref i, arg);
                            break;
                        case "--list-entries":
                            options.ListEntries = RequireValue(args, ref i, arg);
                            break;
                        case "--wpd":
                            options.WpdPath = RequireValue(args, ref i, arg);
                            break;
                        case "--help":
                        case "-h":
                            options.ShowHelp = true;
                            break;
                        default:
                            throw new ArgumentException($"Unknown argument: {arg}");
                    }
                }

                return options;
            }

            private static string RequireValue(string[] args, ref int index, string arg)
            {
                if (index + 1 >= args.Length)
                    throw new ArgumentException($"Missing value for {arg}.");

                return args[++index];
            }

            public static void PrintHelp()
            {
                Console.WriteLine("Pulse.YkdProbe - read-only YKD format inspector");
                Console.WriteLine();
                Console.WriteLine("Usage: Pulse.YkdProbe [options]");
                Console.WriteLine();
                Console.WriteLine("  --game <path>        Game root or white_data directory.");
                Console.WriteLine("  --listing <path>     Explicit filelist*.win32.bin path.");
                Console.WriteLine("  --filter <text>      Only packages whose path contains the text (default: gui/).");
                Console.WriteLine("  --all                Do not filter packages.");
                Console.WriteLine("  --out <path>         Output directory (default: %TEMP%\\pulse-ykd-probe).");
                Console.WriteLine("  --max-packages <n>   Stop after n packages with ykd files.");
                Console.WriteLine("  --max-files <n>      Stop after n ykd files per package.");
                Console.WriteLine("  --details <n>        Detailed reports per package in report.txt (default: 3).");
                Console.WriteLine("  --max-frames <n>     Frame rows printed per frame group (default: 24).");
                Console.WriteLine("  --extract            Write the extracted .ykd files.");
                Console.WriteLine("  --extract-entry <n>  Extract one top-level listing entry by name.");
                Console.WriteLine("  --list-entries <t>   List top-level entries whose name contains the text.");
                Console.WriteLine("  --wpd <path>         Analyze a standalone .grs/.wpd file (single-file WPD).");
                Console.WriteLine("  --help               Show this help.");
            }
        }
    }
}
