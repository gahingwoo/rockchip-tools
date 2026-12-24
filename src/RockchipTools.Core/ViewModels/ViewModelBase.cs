// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RockchipTools.Core.ViewModels;

public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _isBusy;
    private int _running;
    private string? _errorCode;

    public bool IsBusy { get => _isBusy; protected set => Set(ref _isBusy, value); }

    // Error code from the backend, or null. The page maps it to a string.
    public string? ErrorCode { get => _errorCode; protected set => Set(ref _errorCode, value); }

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // Runs a backend call, sets IsBusy and ErrorCode around it.
    // Two calls at once: busy until the last one ends.
    protected async Task RunAsync(Func<Task> work)
    {
        _running++;
        IsBusy = true;
        ErrorCode = null;
        try { await work(); }
        catch (BackendException e) { ErrorCode = e.Error.Code; }
        catch (Core.Update.UpdateException e) { ErrorCode = e.Code; }
        catch (OperationCanceledException) { }
        catch (Exception) { ErrorCode = "backend_failed"; }
        finally { IsBusy = --_running > 0; }
    }
}
