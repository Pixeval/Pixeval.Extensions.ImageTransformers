using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Pixeval.Extensions.Common;
using Pixeval.Extensions.ImageTransformers.RealESRGAN;

namespace Pixeval.Extensions.ImageTransformers.Tests;

[TestClass]
public sealed class RealESRGANTests
{
    [TestMethod]
    public async Task SuperResolveAsync_WritesFourTimesLargerPngAndCleansUp()
    {
        var extensionDirectory = Path.GetFullPath(Environment.GetEnvironmentVariable("PIXEVAL_EXTENSION_DIRECTORY")
            ?? Path.Combine(AppContext.BaseDirectory, "../../../../publish"));
        var runtimeDirectory = Path.Combine(extensionDirectory, "RealESRGAN");
        var executable = OperatingSystem.IsWindows() ? "realesrgan-ncnn-vulkan.exe" : "realesrgan-ncnn-vulkan";
        var model = Path.Combine(runtimeDirectory, "models", "realesrgan-x4plus");
        if (!File.Exists(Path.Combine(runtimeDirectory, executable)) || !File.Exists(model + ".bin") || !File.Exists(model + ".param"))
            Assert.Inconclusive($"Set PIXEVAL_EXTENSION_DIRECTORY to the directory containing the RealESRGAN package. Checked {runtimeDirectory}.");

        var temp = Directory.CreateTempSubdirectory("Pixeval-");
        try
        {
            IExtensionsHost host = new ExtensionsHost();
            host.Initialize("en-US", temp.FullName, extensionDirectory, null!);
            using var original = typeof(ExtensionsHost).Assembly.GetManifestResourceStream("logo");
            Assert.IsNotNull(original);
            var (width, height) = ReadPngSize(original);
            using var destination = new MemoryStream();
            await using (var upscaler = new RealESRGAN.RealESRGAN())
                await upscaler.SuperResolveAsync(original, destination);

            Assert.IsEmpty(temp.GetFileSystemInfos());
            destination.Position = 0;
            Assert.AreEqual((width * 4, height * 4), ReadPngSize(destination));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static (int Width, int Height) ReadPngSize(Stream stream)
    {
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.IsTrue(header[..8].SequenceEqual(signature));
        return (BinaryPrimitives.ReadInt32BigEndian(header[16..20]), BinaryPrimitives.ReadInt32BigEndian(header[20..24]));
    }
}
