using AutoUpdaterDotNET;

namespace DevCleaner.Infrastructure;

/// <summary>
/// What one feed parse produced: the update info handed back to AutoUpdater.NET together with the
/// digest that same feed stated for its installer, or null when the feed states none (an XML feed,
/// or a release whose asset carries no digest), leaving the sibling <c>.sha256</c> file as the only
/// source of verification. <paramref name="FeedFormat"/> names the vocabulary the feed was written
/// in — <c>"XML"</c> or <c>"JSON"</c> — so the coordinator reports the update it stored in the same
/// words the check has always logged.
/// </summary>
internal sealed record ParsedFeed(UpdateInfoEventArgs Info, string? Sha256, string FeedFormat);
