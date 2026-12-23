using Duxel.App;
using Duxel.Core;
using Duxel.Fluent2;

namespace DiskCanopy;

internal sealed partial class DiskDashboard
{
    private readonly TimeProvider _clock;
    private readonly UiFluentProgressBar _activity = new(null) { AccessibleName = "Scan progress" };
    private sealed record ProgressReading(ScanProgress Data, long Timestamp);
    private ProgressReading? _progress;
    private long _started, _lastUpdate, _lastSecond;
    private bool _waiting, _finalizing;
    private int _scanErrors;
    private string _lastPath = "";

    internal bool IsScanning => _scanTask is not null;
    internal string ScanStatus => _statusText;

    private void StartScan(string rawPath)
    {
        if (_scanTask is not null || string.IsNullOrWhiteSpace(rawPath))
            return;
        if (_deleting != null)
        {
            Announce("Wait for the deletion to finish, then scan.");
            return;
        }
        string path;
        try
        {
            path = Path.GetFullPath(rawPath.Trim());
        }
        catch (ArgumentException ex)
        {
            _statusText = ex.Message;
            return;
        }
        catch (NotSupportedException ex)
        {
            _statusText = ex.Message;
            return;
        }

        _editing = false;
        _location.Value = path;
        _statusText = "Scanning folder…";
        ClearScan();
        _notice = "";
        _lastPath = DisplayText.Safe(path);
        _lastSecond = -1;
        _started = _lastUpdate = _clock.GetTimestamp();
        _progress = null;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _scanTask = Task.Run(() => _scan(path, token, value =>
        {
            Volatile.Write(ref _progress, new ProgressReading(value, _clock.GetTimestamp()));
            DuxelApp.RequestFrame();
        }));
        WakeWhenFinished(_scanTask);
        DuxelApp.RequestFrame();
    }

    private void ClearScan()
    {
        _history.Clear();
        CloseItemMenu();
        _restore = null;
        _navigateTo = _toggleNode = _folder = null;
        _result = null;
        _hot = null;
        _map = null;
        _selectedText = _query = _hoverText = "";
        _expanded.Clear();
        _treeRows.Items = _tableRows.Items = [];
        _treeRows.Generation++;
        _tableRows.Generation++;
        _tree.Offset = _table.Offset = 0;
        _waiting = _finalizing = _revealSelection = false;
        _scanErrors = 0;
    }

    private void ShowRoot(DiskEntry root)
    {
        if (_folder is null)
        {
            _expanded.Add(root.Id);
            _headingText = DisplayText.Safe(root.Name);
        }
        _folder = root;
        _needsOutline = _needsProjection = _needsChart = true;
    }

    private void UpdatePreview()
    {
        // Keep at most one pending snapshot when the window is hidden or busy.
        var reading = Interlocked.Exchange(ref _progress, null);
        if (_stop!.IsCancellationRequested) return;
        if (reading != null)
        {
            _lastUpdate = reading.Timestamp;
            _lastPath = DisplayText.Safe(reading.Data.LastPath);
            ShowRoot(reading.Data.Root);
            _finalizing = reading.Data.Finalizing;
            _scanErrors = reading.Data.Errors;
        }

        var now = _clock.GetTimestamp();
        long seconds = (long)_clock.GetElapsedTime(_started, now).TotalSeconds;
        long quiet = (long)_clock.GetElapsedTime(_lastUpdate, now).TotalSeconds;
        if (reading == null && _lastSecond == seconds && _waiting == (quiet >= 2)) return;
        _lastSecond = seconds;
        _waiting = quiet >= 2;
        var phase = _finalizing ? "Finalizing totals" : "Scanning";
        var silence = _waiting ? $"   ·   No update for {quiet:N0} s" : "";
        _statusText = $"{phase}   ·   {seconds / 60:00}:{seconds % 60:00}{silence}";
        if (_folder is { } root)
            _statusText += $"   ·   {root.FileCount:N0} files   ·   {root.FolderCount:N0} folders   ·   {Bytes(root.LogicalBytes)} file size";
        if (_scanErrors > 0) _statusText += $"   ·   {_scanErrors:N0} unreadable";
    }

    private static void WakeWhenFinished(Task task) =>
        _ = task.ContinueWith(_ => DuxelApp.RequestFrame(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private void CancelScan()
    {
        _pendingDrive = null;
        _stop?.Cancel();
        _statusText = "Stopping scan…";
    }

    private void CompleteBackgroundWork()
    {
        UpdateDrives();
        CompleteDelete();
        if (_pickerTask is { IsCompleted: true } picker)
        {
            _pickerTask = null;
            if (picker.IsCompletedSuccessfully && picker.Result.Count != 0)
                StartScan(picker.Result[0]);
            else if (picker.Exception is { } error)
                _statusText = error.GetBaseException().Message;
        }

        if (_scanTask is not { } task)
            return;
        if (!task.IsCompleted)
        {
            UpdatePreview();
            return;
        }

        _progress = null;
        _scanTask = null;
        _stop?.Dispose();
        _stop = null;
        if (_pendingDrive is { } path)
        {
            _pendingDrive = null;
            if (task.Exception is { } failure)
                Console.Error.WriteLine(failure.GetBaseException().Message);
            StartScan(path);
            return;
        }
        if (!task.IsCompletedSuccessfully)
        {
            ClearScan();
            _statusText = task.Exception?.GetBaseException().Message ?? "The scan ended before finishing.";
            return;
        }

        var result = task.Result;
        if (!result.RootReadable && !result.Cancelled)
        {
            ClearScan();
            _statusText = result.Issues.Length == 0
                ? "The selected folder could not be read."
                : result.Issues[0].Reason;
            return;
        }

        _result = result;
        ShowRoot(result.Root);
        _statusText = (result.Cancelled ? "Stopped · Showing partial results" : "Scan finished") +
            $"   ·   {result.Elapsed.TotalSeconds:0.00} s   ·   {result.ErrorCount:N0} unreadable folders   ·   {result.SkippedLinks:N0} links skipped";
        if (result.Issues.Length != 0)
            _statusText += "   ·   " + result.Issues[0].Reason;
    }
}
