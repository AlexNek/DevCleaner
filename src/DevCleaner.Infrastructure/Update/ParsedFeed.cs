using AutoUpdaterDotNET;

namespace DevCleaner.Infrastructure;

/// <summary>
/// What one feed parse produced: the update info handed back to AutoUpdater.NET together with the
/// digest that same feed stated for its installer, or null when the feed states none (an XML feed,
/// or a release whose asset carries no digest), leaving the sibling <c>.sha256</c> file as the only
/// source of verification.
/// </summary>
internal sealed record ParsedFeed(UpdateInfoEventArgs Info, string? Sha256);
