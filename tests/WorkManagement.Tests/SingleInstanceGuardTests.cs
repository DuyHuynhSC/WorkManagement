using System;
using System.Threading;
using System.Threading.Tasks;
using WorkManagement.Helpers;

namespace WorkManagement.Tests;

public class SingleInstanceGuardTests
{
    private static (string MutexName, string EventName) CreateUniqueNames()
    {
        var id = Guid.NewGuid().ToString("N");
        return ($@"Local\WorkManagement.Test.Mutex.{id}", $@"Local\WorkManagement.Test.Event.{id}");
    }

    private static T RunOnDedicatedThread<T>(Func<T> action)
    {
        T result = default!;
        Exception? capturedException = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception ex)
            {
                capturedException = ex;
            }
        })
        {
            IsBackground = true
        };

        thread.Start();
        thread.Join();

        if (capturedException != null)
        {
            throw capturedException;
        }

        return result;
    }

    [Fact]
    public void TryAcquire_FirstInstanceSucceeds_SecondInstanceFails()
    {
        var (mutexName, eventName) = CreateUniqueNames();
        using var firstGuard = new SingleInstanceGuard(mutexName, eventName);

        Assert.True(firstGuard.TryAcquire());
        Assert.True(firstGuard.IsPrimaryInstance);

        var (secondAcquired, secondIsPrimary) = RunOnDedicatedThread(() =>
        {
            using var secondGuard = new SingleInstanceGuard(mutexName, eventName);
            return (secondGuard.TryAcquire(), secondGuard.IsPrimaryInstance);
        });

        Assert.False(secondAcquired);
        Assert.False(secondIsPrimary);
    }

    [Fact]
    public void TryAcquire_SucceedsAfterPrimaryInstanceDisposed()
    {
        var (mutexName, eventName) = CreateUniqueNames();
        var firstGuard = new SingleInstanceGuard(mutexName, eventName);

        Assert.True(firstGuard.TryAcquire());
        firstGuard.Dispose();

        var secondAcquired = RunOnDedicatedThread(() =>
        {
            using var secondGuard = new SingleInstanceGuard(mutexName, eventName);
            return secondGuard.TryAcquire();
        });

        Assert.True(secondAcquired);
    }

    [Fact]
    public void SignalPrimaryInstance_TriggersActivationCallback()
    {
        var (mutexName, eventName) = CreateUniqueNames();
        using var primaryGuard = new SingleInstanceGuard(mutexName, eventName);
        using var activatedSignal = new ManualResetEventSlim(false);

        Assert.True(primaryGuard.TryAcquire());
        primaryGuard.StartListeningForActivation(() => activatedSignal.Set());

        var signaled = RunOnDedicatedThread(() =>
        {
            using var secondaryGuard = new SingleInstanceGuard(mutexName, eventName);
            Assert.False(secondaryGuard.TryAcquire());
            return secondaryGuard.SignalPrimaryInstance();
        });

        Assert.True(signaled);
        Assert.True(activatedSignal.Wait(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void SignalPrimaryInstance_ReturnsFalse_WhenNoListenerExists()
    {
        var (mutexName, eventName) = CreateUniqueNames();
        using var guard = new SingleInstanceGuard(mutexName, eventName);

        Assert.False(guard.SignalPrimaryInstance());
    }
}
