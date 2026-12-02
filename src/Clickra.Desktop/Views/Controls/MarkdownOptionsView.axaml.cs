using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views.Controls;

public partial class MarkdownOptionsView : UserControl
{
    private ActionOptionsViewModel? _subscribedOptions;

    public MarkdownOptionsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedOptions is not null)
        {
            _subscribedOptions.TemplatePickRequested -= OnTemplatePickRequested;
            _subscribedOptions = null;
        }
        if (DataContext is ActionOptionsViewModel options)
        {
            options.TemplatePickRequested += OnTemplatePickRequested;
            _subscribedOptions = options;
        }
    }

    private async void OnTemplatePickRequested(object? sender, EventArgs e)
        => await HandleTemplatePickRequestAsync(this, sender);

    internal static async Task HandleTemplatePickRequestAsync(Visual host, object? sender)
    {
        if (sender is not ActionOptionsViewModel options || TopLevel.GetTopLevel(host) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.T("ui_markdown_choose_a_word_template"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Strings.T("ui_markdown_word_file_type")) { Patterns = ["*.docx"] }],
        });
        string? path = files.Count > 0 ? files[0].Path.LocalPath : null;
        if (string.IsNullOrWhiteSpace(path)) options.CancelTemplatePick();
        else options.SetTemplate(path);
    }
}
