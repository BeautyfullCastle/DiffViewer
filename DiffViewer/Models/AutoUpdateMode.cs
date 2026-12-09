namespace DiffViewer.Models;

/// <summary>
/// How DiffViewer handles available updates from the configured update
/// source. Persisted as <c>AppSettings.AutoUpdate</c> in
/// <c>settings.json</c>; added in schema v7. The runtime effect of
/// each value controls how DiffViewer handles an available release:
///
/// <list type="bullet">
///   <item><see cref="Automatic"/>: download releases in the
///     background and apply them silently on the next clean exit when
///     the update service supports it. Otherwise, ask before opening
///     the release page.</item>
///   <item><see cref="NotifyOnly"/>: ask before downloading a release.
///     The default for new installs.</item>
///   <item><see cref="Disabled"/>: skip the update check entirely.
///     Useful for tightly-controlled environments where updates are
///     managed externally, or users who prefer to drive their own
///     upgrade cadence by downloading new installers from the
///     Releases page.</item>
/// </list>
/// </summary>
public enum AutoUpdateMode
{
    Automatic,
    NotifyOnly,
    Disabled,
}
