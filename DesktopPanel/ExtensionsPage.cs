using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DesktopPanel;

internal sealed class ExtensionsPage : StackPanel, IDisposable
{
    private readonly PanelWindow panel;
    private readonly PreferencesStore store;
    private readonly Action refreshModules;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Action<string> report;
    private readonly TextBlock catalogStatus = Ui.Note("");
    private readonly StackPanel installedRows = Ui.Stack();
    private readonly StackPanel catalogRows = Ui.Stack();
    private readonly TextBox repository = Input("GitHub 仓库地址");
    private readonly TextBox revision = Input("分支、标签或提交");
    private readonly TextBox manifestPath = Input("扩展清单路径");
    private readonly Button install;
    private readonly Button reload;
    private IReadOnlyList<CuratedExtension> entries = [];
    private bool catalogRequested;
    private bool catalogLoading;
    private bool installing;
    private bool closed;

    public ExtensionsPage(PanelWindow panel, PreferencesStore store, Action refreshModules, Action<string> report)
    {
        this.panel = panel;
        this.store = store;
        this.refreshModules = refreshModules;
        this.report = report;

        Children.Add(Ui.Text("从 GitHub 安装", 16, true));
        Children.Add(Ui.Note("填写公开仓库地址。版本和清单路径留空时，读取默认分支根目录的 desk-edge-extension.json。"));
        AddInput("GitHub 仓库地址", repository);
        AddInput("分支、标签或提交（可选）", revision);
        AddInput("扩展清单路径（可选）", manifestPath);
        Ui.Gap(this);
        install = Ui.Button("安装扩展", Import, true);
        install.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(install);
        Ui.Gap(this, 16);

        Children.Add(Ui.Text("已安装", 16, true));
        Ui.Gap(this);
        Children.Add(installedRows);
        Ui.Gap(this, 16);

        reload = Ui.Button("刷新收录", () => _ = RefreshCatalogAsync());
        Children.Add(Ui.Split(Ui.Text("收录扩展", 16, true), reload));
        Children.Add(catalogStatus);
        Children.Add(catalogRows);
        RenderRows();
    }

    public void LoadCatalog()
    {
        if (!catalogRequested)
            _ = RefreshCatalogAsync();
    }

    private void AddInput(string label, TextBox input)
    {
        Ui.Gap(this, 6);
        Children.Add(Ui.Text(label, 12, true));
        Children.Add(input);
    }

    private static TextBox Input(string label)
    {
        var input = new TextBox { MaxLength = 400 };
        AutomationProperties.SetName(input, label);
        return input;
    }

    private void Import()
    {
        var source = ExtensionSource.Parse(repository.Text, revision.Text, manifestPath.Text);
        if (source is null)
        {
            report("请输入 GitHub 仓库地址，例如 https://github.com/user/repo，并检查版本与清单路径。");
            return;
        }
        _ = InstallAsync(source);
    }

    private async Task InstallAsync(ExtensionSource source, InstalledExtension? current = null)
    {
        if (installing || closed)
            return;

        installing = true;
        report("正在下载扩展清单…");
        RenderRows();
        try
        {
            var extension = await ExtensionRepository.DownloadAsync(source, lifetime.Token);
            if (closed)
                return;

            var match = store.Value.Extensions.FirstOrDefault(item => item.Manifest.Id == extension.Manifest.Id);
            if (current is not null && current.Manifest.Id != extension.Manifest.Id)
            {
                report("扩展标识已变更，请使用「安装扩展」另行安装。");
                return;
            }
            if (match is not null && !match.Source.SameProject(source))
            {
                report("此扩展标识已被其他来源占用。");
                return;
            }
            if (!panel.SetExtension(extension, remove: false))
            {
                report("无法保存扩展，请检查本地设置目录是否可写。");
                return;
            }
            refreshModules();
            report(match is null ? $"已安装「{extension.Manifest.Name}」。" : $"已更新「{extension.Manifest.Name}」。");
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or FormatException or OperationCanceledException)
        {
            if (!closed)
                report(error is JsonException or FormatException
                    ? "扩展清单格式无效或版本不受支持。"
                    : "无法下载扩展，请检查网络、仓库权限、版本和清单路径。");
        }
        finally
        {
            installing = false;
            if (!closed)
                RenderRows();
        }
    }

    private void Remove(InstalledExtension extension)
    {
        if (installing || closed)
            return;
        if (!panel.SetExtension(extension, remove: true))
        {
            report("无法保存移除操作。");
            return;
        }
        refreshModules();
        RenderRows();
        report($"已移除「{extension.Manifest.Name}」。");
    }

    private async Task RefreshCatalogAsync()
    {
        if (catalogLoading || closed)
            return;

        catalogRequested = catalogLoading = true;
        reload.IsEnabled = false;
        catalogStatus.Text = "正在读取收录列表…";
        try
        {
            var result = await ExtensionRepository.ReadCatalogAsync(lifetime.Token);
            if (closed)
                return;
            entries = result;
            catalogStatus.Text = entries.Count == 0 ? "暂时没有收录的扩展。" : "";
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or FormatException or OperationCanceledException)
        {
            if (!closed)
                catalogStatus.Text = "无法读取收录列表。你仍可从 GitHub 仓库地址安装。";
        }
        finally
        {
            catalogLoading = false;
            if (!closed)
            {
                reload.IsEnabled = true;
                RenderRows();
            }
        }
    }

    private void RenderRows()
    {
        install.IsEnabled = !installing;
        installedRows.Children.Clear();
        var installed = store.Value.Extensions;
        if (installed.Count == 0)
            installedRows.Children.Add(Ui.Note("还没有安装扩展。"));

        foreach (var entry in installed)
        {
            var update = Ui.Button("更新", () => _ = InstallAsync(entry.Source, entry));
            var remove = Ui.Button("移除", () => Remove(entry));
            update.IsEnabled = remove.IsEnabled = !installing;
            AddRow(installedRows, entry.Manifest.Name, entry.Manifest.Description, entry.Source, Ui.Buttons(update, remove));
        }

        catalogRows.Children.Clear();
        foreach (var entry in entries)
        {
            bool current = installed.Any(item => item.Source == entry.Source);
            var add = Ui.Button(current ? "已安装" : "安装", () => _ = InstallAsync(entry.Source), true);
            add.IsEnabled = !installing && !current;
            AddRow(catalogRows, entry.Name, entry.Description, entry.Source, add);
        }
    }

    private static void AddRow(StackPanel rows, string name, string description, ExtensionSource source, FrameworkElement actions)
    {
        var content = Ui.Stack();
        content.Children.Add(Ui.Split(Ui.Text(name, 14, true), actions));
        content.Children.Add(Ui.Note(description));
        content.Children.Add(Ui.Note($"{source.Repository} · {source.Revision}"));
        var box = Ui.Box(content);
        box.SetResourceReference(Border.BackgroundProperty, "SettingsCard");
        rows.Children.Add(box);
    }

    public void Dispose()
    {
        closed = true;
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
