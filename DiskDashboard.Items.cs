using Duxel.App;
using Duxel.Core;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
    private readonly Action<string, bool> _reveal;
    private readonly Action<string> _recycle, _delete;
    private readonly UiState<bool> _itemMenuOpen = new(false);
    private UiWidget? _itemMenu;
    private UiVector2 _itemMenuAt;
    private (DiskEntry Entry, Task Work, bool Permanently)? _deleting;
    private UiFluentDialog? _confirmDelete;
    private bool _keepTableOffset, _dismissClick, _dismissRightClick, _listOpen;
    private string _notice = "";

    // Includes the drop-down lists, which can open over the map.
    private bool OverlayOpen => _listOpen || _itemMenuOpen.Value || _confirmDelete is { IsOpen: true };

    private void TrackMenuDismissal(UiImmediateContext ui)
    {
        // The press that closes the menu must not also open the item under it.
        if (ui.IsMouseClicked(0)) _dismissClick = OverlayOpen;
        else if (!ui.IsMouseDown(0) && !ui.IsMouseReleased(0)) _dismissClick = false;
        // Rows cannot tell whether the menu covers them, so this press only closes it.
        _dismissRightClick = ui.IsMouseClicked(1) && OverlayOpen;
        if (_dismissRightClick) _itemMenuOpen.Value = false;
        if (ui.IsMouseClicked(0) || ui.IsMouseClicked(1)) _notice = "";
    }

    private void OpenItemMenu(DiskEntry entry, UiVector2 at, bool fromMap)
    {
        // Preview entries are summaries. Wait for the complete tree before acting on a path.
        if (IsScanning || _drivesOpen.Value || _dismissRightClick) return;
        _itemMenu?.Dispose();
        const string target = "target", reveal = "reveal", recycle = "recycle", back = "back";
        var options = new List<UiMenuOption>
        {
            // Name the target because the menu can cover it.
            new(target, DisplayText.Safe(entry.Parent == null ? entry.FullPath : entry.Name), false)
            {
                Icon = entry.IsDirectory ? RowSymbols.Closed : RowSymbols.File
            },
            UiMenuOption.Separator("heading"),
            new(reveal, entry.IsDirectory ? "Open in File Explorer" : "Show in File Explorer")
            {
                Icon = UiMenuIcon.Create<OpenFolderIcon, OpenFolderIcon>()
            },
            // The scan root, which can be a whole drive, stays out of reach.
            new(recycle, "Move to Recycle Bin", entry.Parent != null && _deleting == null)
            {
                Icon = UiMenuIcon.Create<RecycleIcon, RecycleIcon>(), SecondaryContent = Bytes(entry.AllocatedBytes)
            }
        };
        if (fromMap)
        {
            options.Add(UiMenuOption.Separator("divider"));
            options.Add(new(back, "Go back", _history.Count != 0 || _folder?.Parent != null)
            {
                Icon = UiMenuIcon.Create<BackIcon, BackIcon>(), SecondaryContent = "Alt+Left"
            });
        }
        _itemMenuAt = at;
        _itemMenu = Fluent.Menu("Item actions", Dux.SizedBox(width: 1, height: 1), _itemMenuOpen.Binding, options.ToArray(),
            choice =>
            {
                _itemMenuOpen.Value = false;
                if (choice == reveal) Reveal(entry);
                else if (choice == recycle) Delete(entry, permanently: false);
                else Back();
            },
            onDismissRequest: () => _itemMenuOpen.Value = false, useWindowWorkArea: true,
            options: UiFluentMenuPresentation.DefaultOptions with
            {
                MinimumWidth = 260, MaximumWidth = 420, ItemHeight = _compact ? 32 : 40, DismissOnBack = true
            });
        _itemMenuOpen.Value = true;
        DuxelApp.RequestFrame();
    }

    private void CloseItemMenu()
    {
        _itemMenuOpen.Value = false;
        _confirmDelete?.Close();
    }

    private void DrawItemMenu(UiImmediateContext ui)
    {
        if (_itemMenu != null)
        {
            ui.SetCursorScreenPos(_itemMenuAt);
            _itemMenu.Render(ui);
        }
        _confirmDelete?.Render(ui);
    }

    private void Reveal(DiskEntry entry)
    {
        try { _reveal(entry.FullPath, entry.IsDirectory); }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            Announce(error.Message);
        }
    }

    /// <summary>Splits a path into lines for the dialog. Duxel wraps only at spaces, so a long name would be cut off.</summary>
    internal static string BreakPath(string path)
    {
        const int limit = 44;
        var lines = new System.Text.StringBuilder();
        int start = 0, separator = 0, width = 0, separatorWidth = 0;
        for (int i = 0; i < path.Length;)
        {
            int length = char.IsSurrogatePair(path, i) ? 2 : 1;
            int step = path[i] < 0x80 ? 1 : 2;
            if (width + step > limit)
            {
                // Prefer the last folder boundary or space on this line.
                int end = separator > start ? separator : i;
                lines.Append(path, start, end - start).Append('\n');
                width = end == i ? 0 : width - separatorWidth;
                start = end;
            }
            width += step;
            i += length;
            if (path[i - 1] is '\\' or ' ') (separator, separatorWidth) = (i, width);
        }
        return lines.Append(path, start, path.Length - start).ToString();
    }

    private void ConfirmDelete(DiskEntry entry, string reason)
    {
        _confirmDelete?.Dispose();
        UiFluentDialog? dialog = null;
        void Answer(bool delete)
        {
            if (!dialog!.Close()) return;
            if (delete) Delete(entry, permanently: true);
            else Announce($"Kept   ·   {entry.Name}");
        }
        dialog = _confirmDelete = Fluent.Dialog("Delete permanently?",
            Dux.Column(new(Spacing: 12, MainAxisSize: UiMainAxisSize.Min),
                new UiFluentWrappedText(BreakPath(DisplayText.Safe(entry.FullPath))),
                new UiFluentWrappedText($"File size {Bytes(entry.LogicalBytes)}"),
                new UiFluentWrappedText(reason + " If you delete it now, you cannot restore it.")),
            // Focus starts on the first button, so Enter keeps the item.
            [Fluent.Button("Cancel", () => Answer(false)), Fluent.Button("Delete permanently", () => Answer(true))],
            new(UiDialogType.Alert, 520, LightDismiss: false, Description: reason));
        Announce($"Not moved   ·   {entry.Name}   ·   {reason}");
        dialog.Show();
    }

    private void Delete(DiskEntry entry, bool permanently)
    {
        if (IsScanning || _deleting != null || entry.Parent == null) return;
        var path = entry.FullPath;
        Announce($"{(permanently ? "Deleting permanently" : "Moving to Recycle Bin")}   ·   {path}");
        var action = permanently ? _delete : _recycle;
        var work = Task.Factory.StartNew(() => action(path), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
        _deleting = (entry, work, permanently);
        WakeWhenFinished(work);
    }

    private void CompleteDelete()
    {
        if (_deleting is not { Work.IsCompleted: true } done) return;
        _deleting = null;
        var entry = done.Entry;
        if (done.Work.Exception is { } error)
        {
            var cause = error.GetBaseException();
            if (cause is NotRecyclableException && !done.Permanently) ConfirmDelete(entry, cause.Message);
            else Announce($"{(done.Permanently ? "Not fully deleted" : "Not moved")}   ·   {entry.Name}   ·   {cause.Message}");
            return;
        }

        var root = entry;
        while (root.Parent is { } parent) root = parent;
        // A new scan may have replaced the tree while Windows moved the item.
        if (IsScanning || root != _result?.Root) return;
        Remove(entry);
        Announce(done.Permanently ? $"Deleted permanently   ·   {entry.Name}   ·   {Bytes(entry.AllocatedBytes)}"
            : $"Moved to Recycle Bin   ·   {entry.Name}   ·   {Bytes(entry.AllocatedBytes)}   ·   Empty the bin to free the space");
    }

    private void Remove(DiskEntry entry)
    {
        var owner = entry.Parent!;
        if (!owner.Children!.Remove(entry)) return;
        for (var node = owner; node != null; node = node.Parent)
        {
            node.FileCount -= entry.FileCount;
            node.FolderCount -= entry.FolderCount + (entry.IsDirectory ? 1 : 0);
            node.LogicalBytes -= entry.LogicalBytes;
            node.AllocatedBytes -= entry.AllocatedBytes;
            node.Modified = node.Children!.Aggregate(0L, (newest, child) => Math.Max(newest, child.Modified));
        }

        bool Gone(DiskEntry? node)
        {
            for (; node != null; node = node.Parent)
                if (node == entry) return true;
            return false;
        }
        var kept = _history.Where(view => !Gone(view.Folder)).Reverse().ToArray();
        _history.Clear();
        foreach (var view in kept)
            if (!_history.TryPeek(out var last) || last.Folder != view.Folder) _history.Push(view);
        if (_restore != null && Gone(_restore.Folder)) _restore = null;
        if (Gone(_navigateTo)) _navigateTo = null;
        if (Gone(_toggleNode)) _toggleNode = null;
        if (!Gone(_folder))
        {
            _keepTableOffset = true;
            if (_history.TryPeek(out var top) && top.Folder == _folder) _history.Pop();
        }
        else if (_navigateTo == null)
        {
            // Consume a matching history entry so that the next Back leaves this folder.
            if (_history.TryPeek(out var previous) && previous.Folder == owner) Back();
            else _navigateTo = owner;
        }
        _selectedText = _hoverText = "";
        _needsProjection = _needsOutline = _needsChart = true;
    }

    private void Announce(string message)
    {
        _selectedText = "";
        _statusText = _notice = message;
        DuxelApp.RequestFrame();
    }
}
