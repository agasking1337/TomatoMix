using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace TomatoMix.Services;

public sealed record AvailableUpdateInfo(
    string Version,
    string ReleaseHtmlUrl,
    string? MsiDownloadUrl,
    string? PortableDownloadUrl);

public sealed class UpdateCheckService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/agasking1337/TomatoMix/releases/latest";
    private const string DefaultReleasePageUrl = "https://github.com/agasking1337/TomatoMix/releases/latest";

    private static readonly HttpClient ApiHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private static readonly HttpClient DownloadHttpClient = new()
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    public static string GetCurrentVersionString()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(UpdateCheckService).Assembly;
        var currentVersionText =
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString();

        return TryParseVersion(currentVersionText, out var currentVersion)
            ? currentVersion.ToString()
            : "1.0.0";
    }

    public async Task<AvailableUpdateInfo?> GetAvailableUpdateAsync(CancellationToken cancellationToken)
    {
        if (!TryParseVersion(GetCurrentVersionString(), out var currentVersion))
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        request.Headers.UserAgent.ParseAdd("TomatoMix-UpdateChecker");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await ApiHttpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;

        if (!root.TryGetProperty("tag_name", out var tagNameElement) ||
            tagNameElement.ValueKind != JsonValueKind.String ||
            !TryParseVersion(tagNameElement.GetString(), out var latestVersion))
        {
            return null;
        }

        if (latestVersion <= currentVersion)
            return null;

        string htmlUrl = root.TryGetProperty("html_url", out var htmlUrlElement) &&
                         htmlUrlElement.ValueKind == JsonValueKind.String &&
                         !string.IsNullOrWhiteSpace(htmlUrlElement.GetString())
            ? htmlUrlElement.GetString()!
            : DefaultReleasePageUrl;

        string? msiUrl = null;
        string? portableUrl = null;

        if (root.TryGetProperty("assets", out var assetsElement) &&
            assetsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsElement.EnumerateArray())
            {
                if (!asset.TryGetProperty("name", out var nameProp) ||
                    nameProp.ValueKind != JsonValueKind.String ||
                    !asset.TryGetProperty("browser_download_url", out var urlProp) ||
                    urlProp.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                string? name = nameProp.GetString();
                string? url = urlProp.GetString();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                    continue;

                if (name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    msiUrl = url;
                }
                else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    portableUrl = url;
                }
            }
        }

        return new AvailableUpdateInfo(latestVersion.ToString(), htmlUrl, msiUrl, portableUrl);
    }

    public static bool IsInstalledMsiDeployment()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            return false;

        var fileName = Path.GetFileName(processPath);
        if (fileName.Contains("Portable", StringComparison.OrdinalIgnoreCase))
            return false;

        var dir = Path.GetDirectoryName(processPath);
        if (string.IsNullOrWhiteSpace(dir))
            return false;

        // MSI deployment installs non-single-file build (with TomatoMix.dll beside TomatoMix.exe)
        // under %LocalAppData%\Programs\TomatoMix
        if (File.Exists(Path.Combine(dir, "TomatoMix.dll")))
            return true;

        var localProgramsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "TomatoMix");

        return dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Equals(localProgramsDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
    }

    public static string? ResolvePreferredDownloadUrl(AvailableUpdateInfo updateInfo, out bool useMsiInstaller)
    {
        bool preferMsi = IsInstalledMsiDeployment();
        if (preferMsi && !string.IsNullOrWhiteSpace(updateInfo.MsiDownloadUrl))
        {
            useMsiInstaller = true;
            return updateInfo.MsiDownloadUrl;
        }

        if (!preferMsi && !string.IsNullOrWhiteSpace(updateInfo.PortableDownloadUrl))
        {
            useMsiInstaller = false;
            return updateInfo.PortableDownloadUrl;
        }

        if (!string.IsNullOrWhiteSpace(updateInfo.MsiDownloadUrl))
        {
            useMsiInstaller = true;
            return updateInfo.MsiDownloadUrl;
        }

        if (!string.IsNullOrWhiteSpace(updateInfo.PortableDownloadUrl))
        {
            useMsiInstaller = false;
            return updateInfo.PortableDownloadUrl;
        }

        useMsiInstaller = false;
        return null;
    }

    public async Task<string> DownloadUpdatePackageAsync(
        string downloadUrl,
        string version,
        bool isMsi,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        string updateDir = Path.Combine(Path.GetTempPath(), "TomatoMix", "Updates");
        Directory.CreateDirectory(updateDir);

        string extension = isMsi ? ".msi" : ".exe";
        string targetFileName = $"TomatoMix-{version}{extension}";
        string targetPath = Path.Combine(updateDir, targetFileName);
        string partialPath = targetPath + ".part";

        if (File.Exists(partialPath))
        {
            try { File.Delete(partialPath); } catch { }
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        request.Headers.UserAgent.ParseAdd("TomatoMix-Updater");

        using var response = await DownloadHttpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using (var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var fileStream = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            byte[] buffer = new byte[81920];
            long totalRead = 0;
            int lastReportedPercent = -1;

            while (true)
            {
                int bytesRead = await contentStream.ReadAsync(buffer, cancellationToken);
                if (bytesRead == 0)
                    break;

                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                totalRead += bytesRead;

                if (totalBytes is > 0)
                {
                    int percent = (int)Math.Clamp((totalRead * 100L) / totalBytes.Value, 0L, 100L);
                    if (percent != lastReportedPercent)
                    {
                        lastReportedPercent = percent;
                        progress?.Report(percent);
                    }
                }
            }
        }

        File.Move(partialPath, targetPath, overwrite: true);
        progress?.Report(100);
        return targetPath;
    }

    public bool LaunchBackgroundInstaller(string downloadedPackagePath, bool isMsi)
    {
        try
        {
            string currentExePath = Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "TomatoMix.exe");
            int currentPid = Environment.ProcessId;

            string updateDir = Path.GetDirectoryName(downloadedPackagePath)
                ?? Path.GetTempPath();
            string scriptPath = Path.Combine(updateDir, $"apply-update-{currentPid}.cmd");

            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine("set /a RETRIES=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine($"tasklist /FI \"PID eq {currentPid}\" 2>NUL | find /I \"{currentPid}\" >NUL");
            sb.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
            sb.AppendLine("    set /a RETRIES+=1");
            sb.AppendLine("    if %RETRIES% GEQ 30 goto apply");
            sb.AppendLine("    timeout /t 1 /nobreak >NUL");
            sb.AppendLine("    goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine(":apply");

            if (isMsi)
            {
                string msiReinstallExe = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "TomatoMix",
                    "TomatoMix.exe");

                string launchTarget = File.Exists(currentExePath) ? currentExePath : msiReinstallExe;

                sb.AppendLine($"msiexec.exe /i \"{downloadedPackagePath}\" /qn /norestart");
                sb.AppendLine("if errorlevel 1 (");
                sb.AppendLine($"    msiexec.exe /i \"{downloadedPackagePath}\" /passive /norestart");
                sb.AppendLine(")");
                sb.AppendLine($"if exist \"{msiReinstallExe}\" (");
                sb.AppendLine($"    start \"\" \"{msiReinstallExe}\"");
                sb.AppendLine($") else if exist \"{launchTarget}\" (");
                sb.AppendLine($"    start \"\" \"{launchTarget}\"");
                sb.AppendLine(")");
            }
            else
            {
                sb.AppendLine("set /a COPY_RETRIES=0");
                sb.AppendLine(":copyloop");
                sb.AppendLine($"copy /Y \"{downloadedPackagePath}\" \"{currentExePath}\" >NUL 2>&1");
                sb.AppendLine("if errorlevel 1 (");
                sb.AppendLine("    set /a COPY_RETRIES+=1");
                sb.AppendLine("    if %COPY_RETRIES% LSS 15 (");
                sb.AppendLine("        timeout /t 1 /nobreak >NUL");
                sb.AppendLine("        goto copyloop");
                sb.AppendLine("    )");
                sb.AppendLine(")");
                sb.AppendLine($"start \"\" \"{currentExePath}\"");
            }

            sb.AppendLine($"del /Q \"{downloadedPackagePath}\" >NUL 2>&1");
            sb.AppendLine("del \"%~f0\" >NUL 2>&1");

            File.WriteAllText(scriptPath, sb.ToString(), Encoding.ASCII);

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{scriptPath}\"\"",
                WorkingDirectory = updateDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryParseVersion(string? value, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = value.Trim().TrimStart('v', 'V');
        var suffixIndex = normalized.IndexOfAny(['-', '+']);
        if (suffixIndex >= 0)
            normalized = normalized[..suffixIndex];

        return Version.TryParse(normalized, out version!) && version.Build >= 0;
    }
}
