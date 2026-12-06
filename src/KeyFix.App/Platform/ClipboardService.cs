using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using KeyFix.App.Native;

namespace KeyFix.App.Platform;

public sealed class ClipboardSnapshot
{
    internal ClipboardSnapshot(System.Windows.IDataObject? data, string? text, bool hadData)
    {
        Data = data;
        Text = text;
        HadData = hadData;
    }

    internal System.Windows.IDataObject? Data { get; }
    public string? Text { get; }
    public bool HadData { get; }
    public bool HasText => !string.IsNullOrEmpty(Text);
}

/// <summary>
/// All clipboard access happens on one dedicated STA thread. Snapshots are restored only when the
/// clipboard still contains KeyFix's own data, so a copy made by the user is never overwritten.
/// </summary>
public sealed class ClipboardService : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;

    public ClipboardService()
    {
        _thread = new Thread(Worker)
        {
            IsBackground = true,
            Name = "KeyFix.Clipboard"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public ClipboardSnapshot Capture() => Invoke(CaptureCore);

    public string? GetText() => Invoke(GetTextCore);

    public uint SetText(string text) => Invoke<uint>(() =>
    {
        bool ok = TryClipboard(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, text);
            Clipboard.SetDataObject(data, true);
        });

        if (!ok || !string.Equals(GetTextCore(), text, StringComparison.Ordinal))
            return 0;

        return NativeMethods.GetClipboardSequenceNumber();
    });

    public void RestoreIfUnchanged(ClipboardSnapshot snapshot, uint expectedSequence)
    {
        Invoke(() =>
        {
            if (NativeMethods.GetClipboardSequenceNumber() != expectedSequence) return;
            RestoreCore(snapshot);
        });
    }

    public void Restore(ClipboardSnapshot snapshot) => Invoke(() => RestoreCore(snapshot));

    public void ScheduleRestore(ClipboardSnapshot snapshot, uint expectedSequence, int delayMs = 600)
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(delayMs).ConfigureAwait(false);
            try { RestoreIfUnchanged(snapshot, expectedSequence); }
            catch { /* clipboard is best-effort */ }
        });
    }

    private ClipboardSnapshot CaptureCore()
    {
        try
        {
            var source = Clipboard.GetDataObject();
            if (source is null) return new ClipboardSnapshot(null, null, false);
            string? text = TryGetText(source);
            var copy = new DataObject();
            int copied = 0;

            foreach (var format in source.GetFormats(false))
            {
                if (copied >= 16) break;
                try
                {
                    if (!source.GetDataPresent(format, false)) continue;
                    var value = source.GetData(format, false);
                    if (value is null) continue;
                    if (value is Stream stream)
                    {
                        using var memory = new MemoryStream();
                        stream.CopyTo(memory);
                        value = new MemoryStream(memory.ToArray());
                    }

                    copy.SetData(format, value);
                    copied++;
                }
                catch
                {
                    // Some clipboard formats are delayed or owner-scoped; skip them.
                }
            }

            if (copied == 0 && text is not null)
                copy.SetData(DataFormats.UnicodeText, text);

            return new ClipboardSnapshot(copy, text, true);
        }
        catch
        {
            return new ClipboardSnapshot(null, null, false);
        }
    }

    private static string? GetTextCore()
    {
        try
        {
            if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                return Clipboard.GetText(TextDataFormat.UnicodeText);
            if (Clipboard.ContainsText())
                return Clipboard.GetText();
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetText(System.Windows.IDataObject source)
    {
        try
        {
            if (source.GetDataPresent(DataFormats.UnicodeText, true))
                return source.GetData(DataFormats.UnicodeText, true) as string;
            if (source.GetDataPresent(DataFormats.Text, true))
                return source.GetData(DataFormats.Text, true) as string;
        }
        catch
        {
            // ignored
        }

        return null;
    }

    private static void RestoreCore(ClipboardSnapshot snapshot)
    {
        if (!snapshot.HadData) return;
        try
        {
            if (snapshot.Data is null)
            {
                if (snapshot.Text is not null)
                {
                    TryClipboard(() => Clipboard.SetText(snapshot.Text));
                }
                return;
            }

            TryClipboard(() => Clipboard.SetDataObject(snapshot.Data, true));
        }
        catch
        {
            // Best effort; never log clipboard content.
        }
    }

    private static bool TryClipboard(Action action)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                action();
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(25);
            }
            catch (ExternalException)
            {
                Thread.Sleep(25);
            }
        }

        return false;
    }

    private T Invoke<T>(Func<T> function)
    {
        if (Thread.CurrentThread == _thread) return function();

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try { completion.SetResult(function()); }
            catch (Exception ex) { completion.SetException(ex); }
        });
        return completion.Task.GetAwaiter().GetResult();
    }

    private void Invoke(Action action) => Invoke<object?>(() => { action(); return null; });

    private void Worker()
    {
        foreach (var action in _queue.GetConsumingEnumerable())
        {
            try { action(); }
            catch { /* never terminate the clipboard thread */ }
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        if (!_thread.Join(1000)) { /* background thread */ }
        _queue.Dispose();
    }
}
