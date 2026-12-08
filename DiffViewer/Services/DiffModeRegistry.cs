using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace DiffViewer.Services;

/// <summary>
/// Ordered, immutable list of the <see cref="IDiffModeProvider"/>s the
/// "New diff" dialog should offer. Holds one instance of each provider
/// for the app's lifetime — providers are stateless (they just create
/// form view-models on demand) so a singleton is fine.
///
/// Providers keep their task and option labels. The dialog groups them
/// in registration order, so custom providers work without a dialog change.
/// </summary>
public sealed class DiffModeRegistry
{
    public IReadOnlyList<IDiffModeProvider> Providers { get; }

    public DiffModeRegistry(IReadOnlyList<IDiffModeProvider> providers)
    {
        Providers = new ReadOnlyCollection<IDiffModeProvider>(
            new List<IDiffModeProvider>(providers ?? new List<IDiffModeProvider>()));
    }

    /// <summary>
    /// Registration order sets the order of tasks and their choices in New diff.
    /// Working changes against HEAD is the default and needs only a repository.
    /// </summary>
    public static DiffModeRegistry BuildDefault() => new(new IDiffModeProvider[]
    {
        new WorkingTreeVsHeadProvider(),
        new WorkingTreeVsCommitProvider(),
        new CommitVsCommitProvider(),
        new BranchVsMergeBaseProvider(),
        new ViewStashProvider(),
        new GitHubPullRequestProvider(),
    });
}
