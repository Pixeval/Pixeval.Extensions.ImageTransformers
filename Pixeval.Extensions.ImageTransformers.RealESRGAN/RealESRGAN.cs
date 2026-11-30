// Copyright (c) Pixeval.Extensions.RealESRGAN.
// Licensed under the GPL v3 License.

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Pixeval.Extensions.SDK;

namespace Pixeval.Extensions.ImageTransformers.RealESRGAN;

public class RealESRGAN : IDisposable, IAsyncDisposable
{
    public RealESRGANModel Model { get; set; }

    public RealESRGANOutputType OutputType { get; set; }

    private static string RealESRGANDirectory => Path.Combine(ExtensionsHostBase.ExtensionDirectory, "RealESRGAN");

    private static string ExecutablePath => Path.Combine(
        RealESRGANDirectory,
        OperatingSystem.IsWindows() ? "realesrgan-ncnn-vulkan.exe" : "realesrgan-ncnn-vulkan");

    private static string ModelsDirectory => Path.Combine(RealESRGANDirectory, "models");

    private readonly SemaphoreSlim _runningSignal = new(1, 1);

    private bool _isDisposed;

    public async Task SuperResolveAsync(Stream originalStream, Stream destinationStream)
    {
        if (_isDisposed)
            throw new InvalidOperationException("This Real-ESRGAN instance is already disposed");

        await _runningSignal.WaitAsync();
        try
        {
            var tempDirectory = Directory.CreateDirectory(Path.Combine(ExtensionsHostBase.TempDirectory, Guid.NewGuid().ToString()));
            try
            {
                var inputPath = Path.Combine(tempDirectory.FullName, "input");
                _ = originalStream.Seek(0, SeekOrigin.Begin);
                await using (var inputFile = Helper.OpenAsyncWrite(inputPath))
                    await originalStream.CopyToAsync(inputFile);
                _ = originalStream.Seek(0, SeekOrigin.Begin);

                var outputPath = Path.Combine(tempDirectory.FullName, $"output.{OutputType.GetDescription()}");
                await RunModelAsync(inputPath, outputPath);

                await using var outputFile = Helper.OpenAsyncRead(outputPath);
                await outputFile.CopyToAsync(destinationStream);
            }
            finally
            {
                tempDirectory.Delete(recursive: true);
            }
        }
        finally
        {
            _ = _runningSignal.Release();
        }
    }

    private async Task RunModelAsync(string inputPath, string outputPath)
    {
        using var process = new Process();
        process.StartInfo = new()
        {
            FileName = ExecutablePath,
            WorkingDirectory = RealESRGANDirectory,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            ArgumentList =
            {
                "-i", inputPath,
                "-o", outputPath,
                "-m", ModelsDirectory,
                "-n", Model.GetDescription()
            }
        };

        _ = process.Start();
        var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var stderrTail = ReadErrorTailAsync(process.StandardError);
        await Task.WhenAll(stdout, stderrTail, process.WaitForExitAsync());
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Real-ESRGAN exited with code {process.ExitCode}. {await stderrTail}".TrimEnd());
    }

    private static async Task<string> ReadErrorTailAsync(StreamReader reader)
    {
        var buffer = new char[4096];
        var tail = new StringBuilder(buffer.Length);
        int count;
        while ((count = await reader.ReadAsync(buffer)) > 0)
        {
            tail.Append(buffer, 0, count);
            tail.Remove(0, Math.Max(0, tail.Length - buffer.Length));
        }
        return tail.ToString();
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        if (_isDisposed)
            return;
        _isDisposed = true;
        _runningSignal.Wait();
        _runningSignal.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        await _runningSignal.WaitAsync();
        _runningSignal.Dispose();

        GC.SuppressFinalize(this);
    }
}
