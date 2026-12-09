using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiffViewer.Models;
using DiffViewer.Services;

namespace DiffViewer.ViewModels;

/// <summary>Browses repository objects without changing the checkout or the opposite comparison side.</summary>
public sealed partial class ComparisonSidePickerViewModel(
    IGitComparisonCatalog catalog, string repoPath, DiffSide side, DiffSide opposite, string? rememberedBranch)
    : ObservableObject
{
    public const int HistoryPageSize = 50;
    private ComparisonCatalogResult _snapshot = ComparisonCatalogResult.Empty;
    private IReadOnlyList<ComparisonCommitEntry> _history = [];
    private string? _anchor;
    private int _request;

    public event Action<DiffSide, string?>? SideChosen;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private bool _hasMoreHistory;
    [ObservableProperty] private string? _historyBranchName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibleLocalBranches), nameof(VisibleRemoteBranches), nameof(VisibleStashes),
        nameof(VisibleHistory), nameof(HasVisibleBranches), nameof(HasVisibleHistory))]
    private string _filter = string.Empty;

    public bool WorkingTreeAvailable => !_snapshot.IsBare && !opposite.IsWorkingTree && _snapshot.CurrentHeadSha is not null
        && (HistoryBranchName is not null && HistoryBranchName == _snapshot.CurrentBranchFriendlyName ||
            _snapshot.IsDetachedHead && HistoryBranchName is null or "HEAD" && _anchor == _snapshot.CurrentHeadSha);

    public IReadOnlyList<RefEntry> VisibleLocalBranches
    {
        get
        {
            IEnumerable<RefEntry> branches = _snapshot.LocalBranches;
            if (_snapshot.IsDetachedHead && _snapshot.CurrentHeadSha is { Length: >= 7 } head)
                branches = branches.Prepend(new RefEntry("HEAD", head, head[..7]));
            return branches.Where(row => Matches(row.FriendlyName)).ToArray();
        }
    }
    public IReadOnlyList<RefEntry> VisibleRemoteBranches => _snapshot.RemoteBranches.Where(row => Matches(row.FriendlyName)).ToArray();
    public IReadOnlyList<StashEntry> VisibleStashes => _snapshot.Stashes.Where(row =>
        Matches(row.SymbolicName) || Matches(row.Subject) || Matches(row.TipSha)).ToArray();
    public IReadOnlyList<ComparisonCommitEntry> VisibleHistory => _history.Where(row =>
        Matches(row.Sha) || Matches(row.Subject) || Matches(row.AuthorName)).ToArray();
    public bool HasVisibleBranches => VisibleLocalBranches.Count + VisibleRemoteBranches.Count > 0;
    public bool HasVisibleHistory => VisibleHistory.Count > 0;

    public async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            _snapshot = await Task.Run(() => catalog.Enumerate(repoPath));
            ErrorMessage = _snapshot.ErrorMessage;
            if (ErrorMessage is not null) return;
            OnPropertyChanged(nameof(VisibleLocalBranches));
            OnPropertyChanged(nameof(VisibleRemoteBranches));
            OnPropertyChanged(nameof(VisibleStashes));
            OnPropertyChanged(nameof(HasVisibleBranches));

            var reference = (side as DiffSide.CommitIsh)?.Reference;
            var checkout = side.IsWorkingTree || string.Equals(reference, "HEAD", StringComparison.Ordinal);
            var branches = _snapshot.LocalBranches.Concat(_snapshot.RemoteBranches).ToArray();
            var branch = branches.FirstOrDefault(row => row.FriendlyName == rememberedBranch)
                ?? branches.FirstOrDefault(row => row.FriendlyName == (checkout ? _snapshot.CurrentBranchFriendlyName : reference));
            var anchor = branch?.TipSha ?? (checkout ? _snapshot.CurrentHeadSha : reference);
            if (anchor is not null)
                await BrowseAsync(anchor, branch?.FriendlyName ?? (checkout && _snapshot.IsDetachedHead ? "HEAD" : null));
        }
        catch (Exception error) { ErrorMessage = error.Message; }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private Task BrowseBranchAsync(RefEntry branch) => BrowseAsync(branch.TipSha, branch.FriendlyName);

    private Task BrowseAsync(string anchor, string? branch)
    {
        _request++;
        _anchor = anchor;
        _history = [];
        HistoryBranchName = branch;
        SelectedTabIndex = 0;
        Filter = string.Empty;
        HasMoreHistory = false;
        NotifyHistoryChanged();
        OnPropertyChanged(nameof(WorkingTreeAvailable));
        return LoadPageAsync(anchor, null);
    }

    [RelayCommand]
    private void PickBranchTip(RefEntry branch) =>
        SideChosen?.Invoke(new DiffSide.CommitIsh(branch.FriendlyName), branch.FriendlyName);

    [RelayCommand]
    private void PickCommit(ComparisonCommitEntry commit) =>
        SideChosen?.Invoke(new DiffSide.CommitIsh(commit.Sha), HistoryBranchName);

    [RelayCommand]
    private void PickStash(StashEntry stash) => SideChosen?.Invoke(new DiffSide.CommitIsh(stash.TipSha), null);

    [RelayCommand]
    private void PickWorkingTree()
    {
        if (WorkingTreeAvailable) SideChosen?.Invoke(new DiffSide.WorkingTree(), HistoryBranchName);
    }

    [RelayCommand]
    private async Task LoadMoreHistoryAsync()
    {
        if (_anchor is not null && HasMoreHistory && !IsLoading)
            await LoadPageAsync(_anchor, _history[^1].Sha);
    }

    private async Task LoadPageAsync(string anchor, string? cursor)
    {
        var request = _request;
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var page = await Task.Run(() => catalog.EnumerateHistory(repoPath, anchor, cursor, HistoryPageSize + 1));
            if (request != _request) return;
            _history = [.. _history, .. page.Take(HistoryPageSize)];
            HasMoreHistory = page.Count > HistoryPageSize;
            NotifyHistoryChanged();
        }
        catch (Exception error)
        {
            if (request == _request) ErrorMessage = error.Message;
        }
        finally
        {
            if (request == _request) IsLoading = false;
        }
    }

    private void NotifyHistoryChanged()
    {
        OnPropertyChanged(nameof(VisibleHistory));
        OnPropertyChanged(nameof(HasVisibleHistory));
    }

    private bool Matches(string text) => text.Contains(Filter, StringComparison.OrdinalIgnoreCase);
}
