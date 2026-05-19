using System.Drawing;
using System.Runtime.InteropServices;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: GenerateAppIcon <source.png> <output.ico>");
    return 1;
}

var sourcePath = Path.GetFullPath(args[0]);
var outputPath = Path.GetFullPath(args[1]);

if (!File.Exists(sourcePath))
{
    Console.Error.WriteLine($"Source not found: {sourcePath}");
    return 1;
}

Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

using var source = Image.FromFile(sourcePath);
var sizes = new[] { 16, 32, 48, 64, 128, 256 };
using var stream = File.Create(outputPath);
using var writer = new BinaryWriter(stream);

writer.Write((ushort)0);
writer.Write((ushort)1);
writer.Write((ushort)sizes.Length);

var imageOffset = 6 + (16 * sizes.Length);
var pngDataList = new List<byte[]>();

foreach (var size in sizes)
{
    using var bitmap = new Bitmap(source, new Size(size, size));
    using var ms = new MemoryStream();
    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
    pngDataList.Add(ms.ToArray());
}

foreach (var (size, index) in sizes.Select((s, i) => (s, i)))
{
    var data = pngDataList[index];
    writer.Write((byte)size);
    writer.Write((byte)size);
    writer.Write((byte)0);
    writer.Write((byte)0);
    writer.Write((ushort)1);
    writer.Write((ushort)32);
    writer.Write(data.Length);
    writer.Write(imageOffset);
    imageOffset += data.Length;
}

foreach (var data in pngDataList)
    writer.Write(data);

Console.WriteLine($"Wrote {outputPath} ({sizes.Length} sizes from {sourcePath})");
return 0;
