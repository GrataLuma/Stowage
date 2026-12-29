using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;
using Stowage.App.Localization;
using Stowage.App.Views;
using Stowage.Core.Backup;

namespace Stowage.App.Infrastructure;

public sealed class WindowsShell : IShell
{
    public Window? Owner { get; set; }

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(Owner) == true ? dialog.FolderName : null;
    }

    public string? PickFile(string title, string? filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? PickNewFile(string title, string suggestedName, string filter)
    {
        // The dialog must not offer to replace an existing file, because that never happens.
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedName,
            Filter = filter,
            AddExtension = false,
            OverwritePrompt = false,
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public async Task<SkipAnswer> AskToSkipAsync(SourceProblem problem) =>
        await Application.Current.Dispatcher.InvokeAsync(() => SkipDialog.Ask(Owner, problem));

    public void ShowInFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose();

    public void OpenFolder(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public bool CopyFile(string path)
    {
        var data = new DataObject();
        data.SetFileDropList(new StringCollection { path });
        return Copy(data);
    }

    public bool CopyPassword(string password) => Copy(CreatePasswordData(password));

    internal static DataObject CreatePasswordData(string password)
    {
        var data = new DataObject();
        data.SetText(password);

        // Documented formats that keep the content out of the clipboard history, synchronization and managers.
        foreach (string format in (string[])["ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard"])
        {
            data.SetData(format, new MemoryStream(BitConverter.GetBytes(0)));
        }

        return data;
    }

    public void PrintPassword(string password)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        FlowDocument document = PasswordSheet.Create(password, DateTime.Now);
        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, "Stowage");
    }

    private static bool Copy(DataObject data)
    {
        try
        {
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
