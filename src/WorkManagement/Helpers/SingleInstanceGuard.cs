using System;
using System.Threading;

namespace WorkManagement.Helpers;

public sealed class SingleInstanceGuard : IDisposable
{
    public const string DefaultMutexName = @"Local\WorkManagement.SingleInstance.Mutex";
    public const string DefaultActivateEventName = @"Local\WorkManagement.SingleInstance.ActivateEvent";

    private readonly string _mutexName;
    private readonly string _activateEventName;
    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _registeredWait;
    private bool _ownsMutex;
    private bool _disposed;

    public SingleInstanceGuard(
        string mutexName = DefaultMutexName,
        string activateEventName = DefaultActivateEventName)
    {
        _mutexName = mutexName;
        _activateEventName = activateEventName;
    }

    public bool IsPrimaryInstance => _ownsMutex;

    public bool TryAcquire()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_ownsMutex)
        {
            return true;
        }

        var mutex = new Mutex(initiallyOwned: true, name: _mutexName, out bool createdNew);
        if (createdNew)
        {
            _mutex = mutex;
            _ownsMutex = true;
            return true;
        }

        bool acquired = false;
        try
        {
            acquired = mutex.WaitOne(0, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (acquired)
        {
            _mutex = mutex;
            _ownsMutex = true;
            return true;
        }

        mutex.Dispose();
        return false;
    }

    public void StartListeningForActivation(Action onActivated)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onActivated);

        if (!_ownsMutex)
        {
            throw new InvalidOperationException("Only the primary instance can listen for activation signals.");
        }

        if (_activateEvent != null)
        {
            return;
        }

        _activateEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, _activateEventName);
        _registeredWait = ThreadPool.RegisterWaitForSingleObject(
            _activateEvent,
            (_, timedOut) =>
            {
                if (!timedOut && !_disposed)
                {
                    onActivated();
                }
            },
            state: null,
            millisecondsTimeOutInterval: Timeout.Infinite,
            executeOnlyOnce: false);
    }

    public bool SignalPrimaryInstance()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(_activateEventName, out var existingEvent))
            {
                using (existingEvent)
                {
                    return existingEvent.Set();
                }
            }
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _registeredWait?.Unregister(null);
        _registeredWait = null;

        _activateEvent?.Dispose();
        _activateEvent = null;

        if (_mutex != null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
            }

            _mutex.Dispose();
            _mutex = null;
            _ownsMutex = false;
        }
    }
}
