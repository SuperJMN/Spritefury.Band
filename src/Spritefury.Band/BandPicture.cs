using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Spritefury.Band;

/// <summary>A drawing as red, green, blue and alpha bytes, with what it takes to fit it to the band.</summary>
public sealed record BandPicture(int Width, int Height, byte[] Pixels)
{
    /// <summary>Colours of a drawing on the band: fewer of them make it lighter to send.</summary>
    private const int Colours = 64;

    /// <summary>The frames of a sheet described by the JSON next to it, of a GIF or of a still image, with their milliseconds.</summary>
    public static IReadOnlyList<(BandPicture Picture, int Milliseconds)> Read(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException($"No se puede leer la imagen {Path.GetFileName(path)}.");
        var sheet = Path.ChangeExtension(path, ".json");
        if (File.Exists(sheet) && JsonNode.Parse(File.ReadAllText(sheet)) is JsonObject atlas && atlas.ContainsKey("frameWidth"))
        {
            var image = Decode(codec, 0);
            var (width, height, columns) = ((int)atlas["frameWidth"]!, (int)atlas["frameHeight"]!, (int)atlas["columns"]!);
            var usual = (int?)atlas["defaultDurationMs"] ?? 100;
            return Enumerable.Range(0, (int)atlas["frameCount"]!)
                .Select(i => (image.Crop(i % columns * width, i / columns * height, width, height),
                    (int?)atlas["durationOverrides"]?[i.ToString()] ?? usual))
                .ToArray();
        }

        return codec.FrameCount < 2
            ? [(Decode(codec, 0), 100)]
            : codec.FrameInfo.Select((x, i) => (Decode(codec, i), x.Duration > 0 ? x.Duration : 100)).ToArray();
    }

    /// <summary>The smallest box that holds everything visible in all the pictures, which have the same size.</summary>
    public static (int X, int Y, int Width, int Height) Bounds(IEnumerable<BandPicture> pictures)
    {
        var (left, top, right, bottom) = (int.MaxValue, int.MaxValue, 0, 0);
        foreach (var picture in pictures)
        {
            for (var i = 0; i < picture.Width * picture.Height; i++)
            {
                if (picture.Pixels[(i * 4) + 3] == 0)
                {
                    continue;
                }

                var (x, y) = (i % picture.Width, i / picture.Width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            }
        }

        return right == 0 ? (0, 0, 1, 1) : (left, top, right - left, bottom - top);
    }

    public BandPicture Crop(int x, int y, int width, int height)
    {
        var result = new byte[width * height * 4];
        for (var row = Math.Max(0, -y); row < height && y + row < Height; row++)
        {
            var skipped = Math.Max(0, -x);
            var length = Math.Min(width - skipped, Width - x - skipped);
            if (length > 0)
            {
                Pixels.AsSpan(((((y + row) * Width) + x + skipped) * 4), length * 4).CopyTo(result.AsSpan(((row * width) + skipped) * 4));
            }
        }

        return new BandPicture(width, height, result);
    }

    /// <summary>Each new pixel is the average of the area it covers, so whole enlargements keep the pixels sharp.</summary>
    public BandPicture Resize(int width, int height)
    {
        var columns = Shares(Width, width);
        var rows = Shares(Height, height);
        var result = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double red = 0, green = 0, blue = 0, alpha = 0;
                foreach (var (fromY, shareY) in rows[y])
                {
                    foreach (var (fromX, shareX) in columns[x])
                    {
                        var at = ((fromY * Width) + fromX) * 4;
                        var weight = shareX * shareY * Pixels[at + 3];
                        red += Pixels[at] * weight;
                        green += Pixels[at + 1] * weight;
                        blue += Pixels[at + 2] * weight;
                        alpha += weight;
                    }
                }

                if (alpha < 0.5)
                {
                    continue;
                }

                var to = ((y * width) + x) * 4;
                result[to] = Byte(red / alpha);
                result[to + 1] = Byte(green / alpha);
                result[to + 2] = Byte(blue / alpha);
                result[to + 3] = Byte(alpha);
            }
        }

        return new BandPicture(width, height, result);
    }

    /// <summary>As big as possible in a square, centred. Enlargements are whole when there is room.</summary>
    public BandPicture Fit(int side)
    {
        var factor = Math.Min((double)side / Width, (double)side / Height);
        factor = factor >= 2 ? Math.Floor(factor) : factor;
        var (width, height) = (Math.Max(1, (int)Math.Round(Width * factor)), Math.Max(1, (int)Math.Round(Height * factor)));
        return Resize(width, height).Crop((width - side) / 2, (height - side) / 2, side, side);
    }

    /// <summary>Darker, and fading to black over the last <paramref name="rows"/>, so that combatants stand out.</summary>
    public BandPicture Shade(double brightness, int rows)
    {
        var result = Pixels.ToArray();
        for (var i = 0; i < result.Length; i++)
        {
            var row = i / 4 / Width;
            result[i] = i % 4 == 3 ? (byte)255 : (byte)(result[i] * brightness * Math.Min(1, (Height - row) / (double)rows));
        }

        return new BandPicture(Width, Height, result);
    }

    /// <summary>A PNG with a palette.</summary>
    public byte[] ToPng()
    {
        var (palette, indexes) = Reduce();
        using var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8;
        header[9] = 3;
        Chunk(file, "IHDR", header);
        Chunk(file, "PLTE", palette.SelectMany(x => new[] { x.R, x.G, x.B }).ToArray());
        Chunk(file, "tRNS", palette.Select(x => x.A).ToArray());
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            for (var y = 0; y < Height; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(indexes, y * Width, Width);
            }
        }

        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    /// <summary>Halves the group of colours with the widest range until there are enough groups, and averages each one.</summary>
    private (Colour[] Palette, byte[] Indexes) Reduce()
    {
        var counts = new Dictionary<Colour, int>();
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            var colour = At(i);
            counts[colour] = counts.GetValueOrDefault(colour) + 1;
        }

        var groups = new List<KeyValuePair<Colour, int>[]> { counts.ToArray() };
        while (groups.Count < Colours)
        {
            var (group, channel, range) = groups
                .SelectMany(x => Enumerable.Range(0, 4).Select(c => (Group: x, Channel: c, Range: x.Max(p => p.Key[c]) - x.Min(p => p.Key[c]))))
                .MaxBy(x => x.Range * Math.Sqrt(x.Group.Sum(p => (double)p.Value)));
            if (range == 0)
            {
                break;
            }

            var sorted = group.OrderBy(x => x.Key[channel]).ToArray();
            var half = sorted.Sum(x => (long)x.Value) / 2;
            var cut = 0;
            for (long seen = 0; cut < sorted.Length - 1 && (cut == 0 || seen + sorted[cut].Value <= half); cut++)
            {
                seen += sorted[cut].Value;
            }

            groups.Remove(group);
            groups.Add(sorted[..cut]);
            groups.Add(sorted[cut..]);
        }

        var palette = groups.Select(Average).ToArray();
        var places = groups.SelectMany((group, i) => group.Select(x => (x.Key, Place: (byte)i))).ToDictionary(x => x.Key, x => x.Place);
        var indexes = new byte[Width * Height];
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i] = places[At(i * 4)];
        }

        return (palette, indexes);
    }

    private static Colour Average(KeyValuePair<Colour, int>[] group)
    {
        var total = group.Sum(x => (double)x.Value);
        byte Mean(int channel) => Byte(group.Sum(x => (double)x.Key[channel] * x.Value) / total);
        return new Colour(Mean(0), Mean(1), Mean(2), Mean(3));
    }

    /// <summary>Invisible pixels count as one colour.</summary>
    private Colour At(int i) => Pixels[i + 3] == 0 ? default : new Colour(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);

    /// <summary>For each new position, the old ones it covers and how much of it each one fills.</summary>
    private static (int From, double Share)[][] Shares(int before, int after)
    {
        var step = (double)before / after;
        return Enumerable.Range(0, after).Select(i =>
        {
            var (start, end) = (i * step, (i + 1) * step);
            return Enumerable.Range((int)start, Math.Max(1, (int)Math.Ceiling(end - 1e-9) - (int)start))
                .Where(x => x < before)
                .Select(x => (x, Math.Max(0, Math.Min(end, x + 1) - Math.Max(start, x)) / step))
                .ToArray();
        }).ToArray();
    }

    private static BandPicture Decode(SKCodec codec, int frame)
    {
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels(), new SKCodecOptions(frame));
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            throw new InvalidDataException($"No se puede leer el fotograma {frame}: {result}.");
        }

        return new BandPicture(info.Width, info.Height, bitmap.GetPixelSpan().ToArray());
    }

    private static void Chunk(Stream file, string kind, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(kind), .. data];
        var number = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32.HashToUInt32(body));
        file.Write(number);
    }

    private static byte Byte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private readonly record struct Colour(byte R, byte G, byte B, byte A)
    {
        public int this[int channel] => channel switch { 0 => R, 1 => G, 2 => B, _ => A };
    }
}
