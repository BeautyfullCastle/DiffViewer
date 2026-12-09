using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.ViewModels;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.ViewModels;

public sealed class UpdateNotificationViewModelTests
{
    [Fact]
    public async Task StartAsync_WhenDisabled_DoesNotCheck()
    {
        var updates = new FakeUpdateService();
        using var sut = NewVm(updates, () => AutoUpdateMode.Disabled);

        await sut.StartAsync(CancellationToken.None);

        updates.CheckCalls.Should().Be(0);
    }

    [Fact]
    public async Task StartAsync_WhenNotifyOnly_PromptsWithoutDownloading()
    {
        var available = NewAvailable("2.0.0");
        var updates = new FakeUpdateService { CheckResult = available };
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly);
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;

        await sut.StartAsync(CancellationToken.None);

        promptCount.Should().Be(1);
        sut.PendingVersion.Should().Be("2.0.0");
        updates.DownloadCalls.Should().BeEmpty();
        updates.ApplyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_WhenNotifyOnly_DoesNotPromptTwiceForSameVersionInSession()
    {
        var updates = new FakeUpdateService { CheckResult = NewAvailable("2.0.0") };
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly);
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;

        await sut.StartAsync(CancellationToken.None);
        await sut.StartAsync(CancellationToken.None);

        promptCount.Should().Be(1);
        updates.CheckCalls.Should().Be(2);
    }

    [Fact]
    public async Task StartAsync_WhenChecksOverlap_RequestsOnlyOnePrompt()
    {
        var updates = new FakeUpdateService { CheckResult = NewAvailable("2.0.0") };
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly);
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;

        await Task.WhenAll(
            sut.StartAsync(CancellationToken.None),
            sut.StartAsync(CancellationToken.None));

        promptCount.Should().Be(1);
        updates.DownloadCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateNow_DownloadsAndQueuesAfterApproval()
    {
        var available = NewAvailable("3.1.2");
        var updates = new FakeUpdateService { CheckResult = available };
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly);
        await sut.StartAsync(CancellationToken.None);

        await sut.UpdateNowCommand.ExecuteAsync(null);

        updates.DownloadCalls.Should().ContainSingle().Which.Should().BeSameAs(available);
        updates.ApplyCalls.Should().ContainSingle().Which.Should().BeSameAs(available);
        sut.StatusText.Should().Contain("3.1.2");
        sut.IsBannerVisible.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateNow_WhenDownloadFails_ShowsErrorAndOffersVersionAgainOnNextCheck()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = NewAvailable("3.1.2"),
            DownloadFailureCount = 1,
        };
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly);
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;
        await sut.StartAsync(CancellationToken.None);

        await sut.UpdateNowCommand.ExecuteAsync(null);
        await sut.StartAsync(CancellationToken.None);

        sut.StatusText.Should().Contain("Could not update").And.Contain("network failed");
        sut.IsBannerVisible.Should().BeTrue();
        promptCount.Should().Be(2);
        updates.ApplyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Later_DoesNotDownloadOrChangeSavedSettings()
    {
        var available = NewAvailable("2.0.0");
        var updates = new FakeUpdateService { CheckResult = available };
        var savedVersions = new List<string?>();
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly,
            setSkipped: version => savedVersions.Add(version));
        await sut.StartAsync(CancellationToken.None);

        sut.LaterCommand.Execute(null);

        updates.DownloadCalls.Should().BeEmpty();
        updates.ApplyCalls.Should().BeEmpty();
        savedVersions.Should().BeEmpty();
        sut.IsBannerVisible.Should().BeFalse();
    }

    [Fact]
    public async Task SkipVersion_PersistsOnlyTheSkippedVersion()
    {
        var updates = new FakeUpdateService { CheckResult = NewAvailable("2.0.0") };
        var savedVersions = new List<string?>();
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly,
            setSkipped: version => savedVersions.Add(version));
        await sut.StartAsync(CancellationToken.None);

        sut.SkipVersionCommand.Execute(null);

        savedVersions.Should().ContainSingle().Which.Should().Be("2.0.0");
        updates.DownloadCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_WhenAutomaticAndSupported_DownloadsAndQueuesSilently()
    {
        var available = NewAvailable("1.5.0");
        var updates = new FakeUpdateService { CheckResult = available, CanAutoApply = true };
        using var sut = NewVm(updates, () => AutoUpdateMode.Automatic);
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;

        await sut.StartAsync(CancellationToken.None);

        promptCount.Should().Be(0);
        updates.DownloadCalls.Should().ContainSingle().Which.Should().BeSameAs(available);
        updates.ApplyCalls.Should().ContainSingle().Which.Should().BeSameAs(available);
        sut.StatusText.Should().Contain("next launch");
    }

    [Fact]
    public async Task StartAsync_WhenAutomaticButServiceNeedsApproval_PromptsWithoutOpeningReleasePage()
    {
        var updates = new FakeUpdateService { CheckResult = NewAvailable("1.5.0"), CanAutoApply = false };
        using var sut = NewVm(updates, () => AutoUpdateMode.Automatic);
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;

        await sut.StartAsync(CancellationToken.None);

        promptCount.Should().Be(1);
        updates.DownloadCalls.Should().BeEmpty();
        updates.ApplyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_WhenVersionWasSkipped_DoesNotPrompt()
    {
        var updates = new FakeUpdateService { CheckResult = NewAvailable("1.5.0") };
        using var sut = NewVm(updates, () => AutoUpdateMode.NotifyOnly, getSkipped: () => "1.5.0");
        var promptCount = 0;
        sut.UpdatePromptRequested += (_, _) => promptCount++;

        await sut.StartAsync(CancellationToken.None);

        promptCount.Should().Be(0);
        updates.DownloadCalls.Should().BeEmpty();
    }

    private static UpdateNotificationViewModel NewVm(
        IUpdateService updates,
        Func<AutoUpdateMode> getMode,
        Func<string?>? getSkipped = null,
        Action<string?>? setSkipped = null) => new(
            updates,
            getMode,
            () => UpdateCheckCadence.StartupOnly,
            getSkipped ?? (() => null),
            setSkipped ?? (_ => { }));

    private static UpdateCheckResult NewAvailable(string version) =>
        new() { IsAvailable = true, Version = version, OpaqueHandle = new object() };

    private sealed class FakeUpdateService : IUpdateService
    {
        public UpdateCheckResult CheckResult { get; set; } = UpdateCheckResult.NoUpdateAvailable;
        public bool CanAutoApply { get; set; }
        public int DownloadFailureCount { get; set; }
        public int CheckCalls { get; private set; }
        public List<UpdateCheckResult> DownloadCalls { get; } = new();
        public List<UpdateCheckResult> ApplyCalls { get; } = new();

        public Task<UpdateCheckResult> CheckAsync(CancellationToken ct)
        {
            CheckCalls++;
            return Task.FromResult(CheckResult);
        }

        public Task DownloadAsync(UpdateCheckResult update, CancellationToken ct)
        {
            DownloadCalls.Add(update);
            if (DownloadFailureCount > 0)
            {
                DownloadFailureCount--;
                throw new InvalidOperationException("network failed");
            }
            return Task.CompletedTask;
        }

        public Task ApplyOnNextLaunchAsync(UpdateCheckResult update, CancellationToken ct)
        {
            ApplyCalls.Add(update);
            return Task.CompletedTask;
        }
    }
}
