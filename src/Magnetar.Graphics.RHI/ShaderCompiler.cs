using System.Diagnostics;

namespace Magnetar.Graphics.RHI;

public readonly record struct ShaderCompileResult(bool Success, byte[] Spirv, string CompilerUsed, string Diagnostics);

/// <summary>
/// Compiles Slang (primary) or GLSL (fallback) shaders into validated SPIR-V 1.3 bytecode.
/// Runs <c>spirv-val</c> automatically when available on the host.
/// </summary>
public static class ShaderCompiler
{
    public const uint SpirvMagic = 0x07230203u;

    public static bool HasSlang => FindTool("slangc") is not null;
    public static bool HasGlslc => FindTool("glslc") is not null;
    public static bool HasSpirvVal => FindTool("spirv-val") is not null;

    /// <summary>Compiles shader source text to SPIR-V bytecode targeting Vulkan 1.3.</summary>
    public static ShaderCompileResult Compile(
        string sourceCode,
        ShaderStage stage,
        ShaderSourceLanguage language = ShaderSourceLanguage.Auto,
        string entryPoint = "main",
        bool validate = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceCode);

        string tempDir = Path.Combine(Path.GetTempPath(), $"magnetar_shader_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            string ext = stage switch
            {
                ShaderStage.Vertex => "vert",
                ShaderStage.Fragment => "frag",
                ShaderStage.Compute => "comp",
                ShaderStage.Task => "task",
                ShaderStage.Mesh => "mesh",
                _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unsupported shader stage.")
            };

            string? slang = FindTool("slangc");
            string? glslc = FindTool("glslc");

            bool useSlang = language == ShaderSourceLanguage.Slang ||
                            (language == ShaderSourceLanguage.Auto && slang is not null);

            string srcPath = Path.Combine(tempDir, useSlang ? $"shader.slang" : $"shader.{ext}");
            string spvPath = Path.Combine(tempDir, "shader.spv");
            File.WriteAllText(srcPath, sourceCode);

            string compilerPath;
            string compilerName;
            string args;

            if (useSlang)
            {
                if (slang is null)
                {
                    return new ShaderCompileResult(false, [], "slangc", "slangc not found on PATH.");
                }

                string slangStage = stage switch
                {
                    ShaderStage.Vertex => "vertex",
                    ShaderStage.Fragment => "fragment",
                    ShaderStage.Compute => "compute",
                    ShaderStage.Task => "amplification",
                    ShaderStage.Mesh => "mesh",
                    _ => "vertex"
                };

                compilerPath = slang;
                compilerName = "slangc";
                args = $"\"{srcPath}\" -target spirv -profile spirv_1_5 -entry {entryPoint} -stage {slangStage} -o \"{spvPath}\"";
            }
            else
            {
                if (glslc is null)
                {
                    return new ShaderCompileResult(false, [], "glslc", "Neither slangc nor glslc found on PATH.");
                }

                compilerPath = glslc;
                compilerName = "glslc";
                args = $"--target-env=vulkan1.3 -fshader-stage={ext} -fentry-point={entryPoint} \"{srcPath}\" -o \"{spvPath}\"";
            }

            var (exitCode, output) = RunProcess(compilerPath, args);
            if (exitCode != 0 || !File.Exists(spvPath))
            {
                return new ShaderCompileResult(false, [], compilerName, output);
            }

            if (validate)
            {
                string? spirvVal = FindTool("spirv-val");
                if (spirvVal is not null)
                {
                    var (valCode, valOut) = RunProcess(spirvVal, $"--target-env vulkan1.3 \"{spvPath}\"");
                    if (valCode != 0)
                    {
                        return new ShaderCompileResult(false, [], $"{compilerName}+spirv-val", valOut);
                    }
                }
            }

            byte[] bytes = File.ReadAllBytes(spvPath);
            return new ShaderCompileResult(true, bytes, compilerName, output);
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException)
            {
                // Best-effort temp cleanup.
            }
        }
    }

    private static string? FindTool(string toolName)
    {
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv))
        {
            return null;
        }

        string exeName = OperatingSystem.IsWindows() ? $"{toolName}.exe" : toolName;
        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(dir, exeName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static (int ExitCode, string Output) RunProcess(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using Process proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to launch '{fileName}'.");

        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        string combined = string.IsNullOrWhiteSpace(stderr) ? stdout : $"{stdout}\n{stderr}".Trim();
        return (proc.ExitCode, combined);
    }
}
