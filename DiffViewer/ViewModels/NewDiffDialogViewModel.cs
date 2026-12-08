using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiffViewer.Models;
using DiffViewer.Services;

namespace DiffViewer.ViewModels;

/// <summary>A left-side task and its provider choices.</summary>
public sealed class NewDiffTask
{
    internal NewDiffTask(string displayName, IReadOnlyList<IDiffModeProvider> options)
    {
        DisplayName = displayName;
        Options = options;
    }

    public string DisplayName { get; }
    public IReadOnlyList<IDiffModeProvider> Options { get; }
    public bool HasOptions => Options.Count > 1;
    internal IDiffModeProvider DefaultOption => Options[0];
    internal IDiffModeProvider? LastOption { get; set; }
}

/// <summary>View-model for the New diff dialog.</summary>
public sealed partial class NewDiffDialogViewModel : ObservableObject
{
    private readonly IDiffLaunchValidator _validator;
    private readonly IGitRefEnumerator _refEnumerator;
    private readonly IGitWorktreeEnumerator _worktreeEnumerator;
    private readonly IRecentContextsService _recentContexts;
    private readonly string? _seedPullRequestUrl;
    private readonly Dictionary<IDiffModeProvider, NewDiffFormViewModelBase> _formCache = new();
    private readonly TaskCompletionSource<DiffLaunchSource?> _tcs;
    private string? _sharedRepoPath;
    private NewDiffTask _selectedTask;
    private IDiffModeProvider _selectedOption;

    public IReadOnlyList<IDiffModeProvider> Providers { get; }
    public IReadOnlyList<NewDiffTask> Tasks { get; }
    public string Title => "New diff";

    public NewDiffDialogViewModel(
        DiffModeRegistry registry,
        IDiffLaunchValidator validator,
        IGitRefEnumerator refEnumerator,
        IGitWorktreeEnumerator worktreeEnumerator,
        IRecentContextsService recentContexts,
        string? prefilledRepoPath = null,
        string? initialProviderId = null,
        string? seedPullRequestUrl = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _refEnumerator = refEnumerator ?? throw new ArgumentNullException(nameof(refEnumerator));
        _worktreeEnumerator = worktreeEnumerator ?? throw new ArgumentNullException(nameof(worktreeEnumerator));
        _recentContexts = recentContexts ?? throw new ArgumentNullException(nameof(recentContexts));
        _sharedRepoPath = prefilledRepoPath;
        _seedPullRequestUrl = seedPullRequestUrl;
        Providers = registry.Providers;
        if (Providers.Count == 0)
            throw new ArgumentException("DiffModeRegistry must have at least one provider.", nameof(registry));

        Tasks = Providers.GroupBy(provider => provider.TaskName, StringComparer.Ordinal)
            .Select(group => new NewDiffTask(group.Key, group.ToArray())).ToArray();
        _selectedOption = Providers.FirstOrDefault(provider =>
            string.Equals(provider.Id, initialProviderId, StringComparison.Ordinal)) ?? Tasks[0].DefaultOption;
        _selectedTask = Tasks.First(task => task.Options.Contains(_selectedOption));
        _selectedTask.LastOption = _selectedOption;
        _tcs = new TaskCompletionSource<DiffLaunchSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        CurrentForm = GetForm(_selectedOption);
        CurrentForm.PropertyChanged += OnFormPropertyChanged;
    }

    public Task<DiffLaunchSource?> Completion => _tcs.Task;

    /// <summary>Null or stale binding updates do not change the active task.</summary>
    public NewDiffTask SelectedTask
    {
        get => _selectedTask;
        set
        {
            if (value is null || !Tasks.Contains(value) || ReferenceEquals(value, _selectedTask)) return;
            Select(value, value.LastOption ?? value.DefaultOption);
        }
    }

    /// <summary>Null or stale provider updates do not change the active option.</summary>
    public IDiffModeProvider SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (value is null || !SelectedTask.Options.Contains(value)) return;
            Select(SelectedTask, value);
        }
    }

    /// <summary>Provider selected by the active task and option.</summary>
    public IDiffModeProvider SelectedProvider
    {
        get => SelectedOption;
        set
        {
            if (value is null || !Providers.Contains(value)) return;
            Select(Tasks.First(task => task.Options.Contains(value)), value);
        }
    }

    public NewDiffFormViewModelBase CurrentForm { get; private set; }
    public bool IsOkEnabled => CurrentForm.IsValid;

    [RelayCommand(CanExecute = nameof(IsOkEnabled))]
    private void Ok()
    {
        if (CurrentForm.IsValid) _tcs.TrySetResult(CurrentForm.BuildLaunchSource());
    }

    [RelayCommand]
    private void Cancel() => _tcs.TrySetResult(null);

    public void ForceCancel() => _tcs.TrySetResult(null);

    private void Select(NewDiffTask task, IDiffModeProvider option)
    {
        if (ReferenceEquals(option, _selectedOption)) return;
        CurrentForm.PropertyChanged -= OnFormPropertyChanged;
        if (CurrentForm is LocalRepoFormViewModelBase localForm) _sharedRepoPath = localForm.RepoPath;
        bool taskChanged = !ReferenceEquals(task, _selectedTask);
        _selectedTask = task;
        _selectedOption = option;
        task.LastOption = option;
        CurrentForm = GetForm(option);
        CurrentForm.PropertyChanged += OnFormPropertyChanged;
        if (taskChanged) OnPropertyChanged(nameof(SelectedTask));
        OnPropertyChanged(nameof(SelectedOption));
        OnPropertyChanged(nameof(SelectedProvider));
        OnPropertyChanged(nameof(CurrentForm));
        OnPropertyChanged(nameof(IsOkEnabled));
        OkCommand.NotifyCanExecuteChanged();
    }

    private NewDiffFormViewModelBase GetForm(IDiffModeProvider provider)
    {
        if (!_formCache.TryGetValue(provider, out var form))
        {
            var dependencies = new FormDependencies(
                _validator, _refEnumerator, _worktreeEnumerator, _recentContexts,
                _sharedRepoPath, _seedPullRequestUrl);
            form = provider.CreateForm(dependencies);
            _formCache[provider] = form;
        }
        else if (form is LocalRepoFormViewModelBase localForm
                 && !string.Equals(localForm.RepoPath, _sharedRepoPath, StringComparison.Ordinal))
        {
            localForm.RepoPath = _sharedRepoPath ?? string.Empty;
        }
        return form;
    }

    private void OnFormPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsOkEnabled));
        OkCommand.NotifyCanExecuteChanged();
    }
}
