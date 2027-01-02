namespace DevCleaner.UI.Services;

/// <summary>
/// The bound busy/view flags of <see cref="ViewModels.MainViewModel"/> as the run coordinators see them.
/// The five observable flags stay single-sourced in the view model; a coordinator in <c>Services\</c>
/// cannot raise their <c>PropertyChanged</c>, so it reads and writes them only through this seam and asks
/// the view model to re-raise the computed cleanup label when its inputs change.
/// </summary>
public interface IMainRunContext
{
    /// <summary>True once the window is visible and the startup snapshot has loaded.</summary>
    bool IsViewReady { get; set; }

    /// <summary>True while a discovery scan is running.</summary>
    bool IsScanning { get; set; }

    /// <summary>True while a cleanup run is executing.</summary>
    bool IsCleaning { get; set; }

    /// <summary>
    /// True while a cleanup holds the run guard but has no executing run yet — the profile save and the
    /// confirmation ahead of it. It occupies <see cref="IsBusy"/> so no scan can start alongside, but it is
    /// deliberately not <see cref="IsCleaning"/>: pause, cancel and stop-for-close all act on a running cleanup
    /// and have nothing to act on here.
    /// </summary>
    bool IsCleanupPending { get; set; }

    /// <summary>True while an active cleanup run is held at the pause gate.</summary>
    bool IsCleanupPaused { get; set; }

    /// <summary>True while a scan runs, a cleanup runs, or a cleanup has reserved the guard ahead of its run.</summary>
    bool IsBusy { get; }

    /// <summary>True once the window's close sequence has begun; no new scan or cleanup run may start.</summary>
    bool IsClosing { get; }

    /// <summary>Re-raises <c>PropertyChanged</c> for the computed cleanup command label.</summary>
    void RaiseCleanupCommandTextChanged();
}
