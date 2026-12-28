using DevCleaner.Domain;

namespace DevCleaner.UI.Test.Fakes;

public sealed class FakeUpdateService : IUpdateService
{
    public UpdateCheckResult? LastCheck { get; set; }

    public event EventHandler<UpdateCheckCompletedEventArgs>? UpdateCheckCompleted;

    public event EventHandler<InstallProgressEventArgs>? InstallProgressChanged;

    public List<bool> Checks { get; } = [];

    public int InstallCalls { get; private set; }

    public void CheckForUpdates(bool reportErrors = false)
    {
        Checks.Add(reportErrors);
    }

    public void InstallUpdate()
    {
        InstallCalls++;
    }

    public void RaiseUpdateCheck(UpdateCheckResult result, bool reportErrors = false, bool isError = false)
    {
        LastCheck = result;
        UpdateCheckCompleted?.Invoke(this, new UpdateCheckCompletedEventArgs(result, reportErrors, isError));
    }

    public void RaiseInstallProgress(InstallProgressEventArgs args)
    {
        InstallProgressChanged?.Invoke(this, args);
    }
}
