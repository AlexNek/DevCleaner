using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Downloads a release installer into the update folder, verifies it against the digest the release
/// states (or the digest its sibling <c>.sha256</c> file publishes) and removes the leftovers of
/// earlier attempts.
/// </summary>
internal sealed class UpdatePackageDownloader
{
    /// <summary>
    /// How long one download read may deliver nothing before the attempt is abandoned. It bounds a
    /// stalled connection without limiting the total time a slow but progressing download needs, and
    /// it ends the attempt instead of letting it hold the single-flight guard.
    /// </summary>
    private static readonly TimeSpan DownloadStallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Bytes moved per read while the installer stream is copied to disk.</summary>
    private const int DownloadBufferSize = 81920;

    private readonly Action<InstallProgressEventArgs> _reportProgress;

    internal UpdatePackageDownloader(Action<InstallProgressEventArgs> reportProgress) =>
        _reportProgress = reportProgress;

    /// <summary>
    /// Downloads the installer over a client owned by this call, so a caller that has no client of
    /// its own still gets a verified file.
    /// </summary>
    internal async Task<string> DownloadInstallerAsync(
        string url, UpdateInstallerTarget target, string? expectedSha256)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DevCleaner-AutoUpdater");
        return await DownloadInstallerAsync(url, target, http, expectedSha256).ConfigureAwait(false);
    }

    internal async Task<string> DownloadInstallerAsync(
        string url, UpdateInstallerTarget target, HttpClient http, string? expectedSha256)
    {
        try
        {
            Directory.CreateDirectory(target.Folder);
            SweepUpdateFolder(target.Folder, DateTime.UtcNow.AddDays(-7));
            await DownloadToFileAsync(http, url, target.FilePath).ConfigureAwait(false);

            // Prefer the digest the feed stated for this asset: GitHub records one for
            // every upload, while a release carries a `.sha256` file only from the
            // version whose workflow started writing it.
            var expected = expectedSha256
                           ?? await DownloadExpectedChecksumAsync(http, url).ConfigureAwait(false);
            await VerifyInstallerAsync(target.FilePath, expected).ConfigureAwait(false);
            return target.FilePath;
        }
        catch
        {
            TryDeleteInstaller(target.FilePath);
            throw;
        }
    }

    /// <summary>
    /// Removes the stale installer files of earlier attempts from an update folder and reports how
    /// many were deleted. Best effort: an absent, inaccessible or concurrently removed folder and a
    /// file another process still holds are simply skipped.
    /// </summary>
    internal static int SweepUpdateFolder(string folder, DateTime olderThanUtc)
    {
        var removed = 0;
        try
        {
            if (!Directory.Exists(folder))
                return 0;

            foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(path) < olderThanUtc && TryDeleteInstaller(path))
                        removed++;
                }
                catch (Exception)
                {
                    // A stale file must not prevent a new attempt.
                }
            }
        }
        catch (Exception)
        {
            // An absent, inaccessible or concurrently removed folder is best effort.
        }

        return removed;
    }

    /// <summary>
    /// Deletes an installer file, reporting whether it succeeded. Cleanup must never hide the
    /// original download or verification failure, so a failure here is swallowed.
    /// </summary>
    internal static bool TryDeleteInstaller(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception)
        {
            // Cleanup must never hide the original download or verification failure.
            return false;
        }
    }

    private async Task DownloadToFileAsync(HttpClient http, string url, string target)
    {
        using var stall = new CancellationTokenSource();
        var token = stall.Token;
        stall.CancelAfter(DownloadStallTimeout);

        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength;
            await using var contentStream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using var file = File.Create(target);

            await CopyDownloadAsync(contentStream, file, stall, totalBytes).ConfigureAwait(false);
            await file.FlushAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (stall.IsCancellationRequested)
        {
            // Cancellation must stop the read itself and let the existing cleanup, failure report
            // and guard release run, so it surfaces as a download failure rather than as a hang.
            throw new HttpRequestException(
                "The installer download stopped making progress and was abandoned.",
                ex);
        }
    }

    private async Task CopyDownloadAsync(
        Stream contentStream, Stream file, CancellationTokenSource stall, long? totalBytes)
    {
        var buffer = new byte[DownloadBufferSize];
        long bytesRead = 0;
        int lastReportedPercent = -1;
        int read;

        while ((read = await contentStream.ReadAsync(buffer.AsMemory(), stall.Token).ConfigureAwait(false)) > 0)
        {
            // Every delivered byte restarts the window: the bound is on a connection that
            // stopped delivering, not on how long the installer itself takes.
            stall.CancelAfter(DownloadStallTimeout);
            await file.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
            bytesRead += read;

            if (totalBytes > 0)
                lastReportedPercent = ReportDownloadProgress(bytesRead, totalBytes.Value, lastReportedPercent);
        }
    }

    /// <summary>
    /// Reports the download percentage once per whole percent reached and returns the value last
    /// reported, so a byte-by-byte copy does not flood the progress listeners.
    /// </summary>
    private int ReportDownloadProgress(long bytesRead, long totalBytes, int lastReportedPercent)
    {
        var percent = (int)(bytesRead * 100 / totalBytes);
        if (percent == lastReportedPercent)
            return lastReportedPercent;

        _reportProgress(new InstallProgressEventArgs(
            InstallProgressState.DownloadProgress, progressPercent: percent));
        return percent;
    }

    private static async Task VerifyInstallerAsync(string target, string expected)
    {
        await using var downloaded = File.OpenRead(target);
        var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(downloaded).ConfigureAwait(false));
        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(expected),
                Convert.FromHexString(actual)))
        {
            throw new CryptographicException("The downloaded installer checksum does not match the release metadata.");
        }
    }

    private static async Task<string> DownloadExpectedChecksumAsync(HttpClient http, string url)
    {
        string text;
        try
        {
            text = await http.GetStringAsync(url + ".sha256").ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new CryptographicException(
                "The release publishes no installer checksum, so the download cannot be verified.",
                ex);
        }

        var expected = text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(token => token.Length == 64 && token.All(Uri.IsHexDigit));
        if (expected is null)
            throw new CryptographicException("The release did not provide a valid installer SHA-256 checksum.");

        return expected;
    }
}
