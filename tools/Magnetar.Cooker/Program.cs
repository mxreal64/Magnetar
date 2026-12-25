using Magnetar.Assets;
using Magnetar.Foundation;

namespace Magnetar.Cooker;

/// <summary>
/// CLI tool that packs a source asset directory into a deterministic, checksummed Magnetar <c>.pak</c> archive.
/// Usage: <c>magnetar-cooker &lt;inputDir&gt; &lt;output.pak&gt;</c>
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: Magnetar.Cooker <inputDirectory> <output.pak>");
            return 1;
        }

        string inputDir = Path.GetFullPath(args[0]);
        string outputPak = Path.GetFullPath(args[1]);

        if (!Directory.Exists(inputDir))
        {
            Logger.Error("Cooker", $"Input directory not found: '{inputDir}'.");
            return 1;
        }

        var archive = new PakArchive();
        int count = 0;

        foreach (string file in Directory.EnumerateFiles(inputDir, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relPath = Path.GetRelativePath(inputDir, file);
            byte[] data = File.ReadAllBytes(file);
            archive.Add(relPath, data);
            count++;
        }

        byte[] pakBytes = archive.ToBytes();
        string? outDir = Path.GetDirectoryName(outputPak);
        if (!string.IsNullOrEmpty(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        File.WriteAllBytes(outputPak, pakBytes);
        Logger.Info("Cooker", $"Packed {count} assets into '{outputPak}' ({pakBytes.Length} bytes).");
        return 0;
    }
}
