// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RockchipTools.Core.Sensors;

public sealed class SensorService
{
    public const int MinIntervalMs = 250;
    public const int MaxIntervalMs = 60000;

    private readonly List<ISensorSource> _sources;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Func<int, CancellationToken, Task> _delay;

    public SensorService(
        IEnumerable<ISensorSource> sources,
        Func<DateTimeOffset>? clock = null,
        Func<int, CancellationToken, Task>? delay = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = sources.ToList();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _delay = delay ?? ((ms, ct) => Task.Delay(ms, ct));
    }

    public IReadOnlyList<string> SensorIds => _sources.Select(s => s.Id).ToList();

    public static int ClampInterval(int intervalMs)
    {
        return Math.Clamp(intervalMs, MinIntervalMs, MaxIntervalMs);
    }

    public SensorSnapshot ReadOnce()
    {
        var readings = new List<SensorReading>(_sources.Count);
        foreach (ISensorSource source in _sources)
        {
            readings.Add(ReadOne(source));
        }

        return new SensorSnapshot(_clock().ToUniversalTime(), readings);
    }

    /// <summary>
    /// One snapshot at once, then one per interval, until cancellation.
    /// Cancellation ends the sequence; it does not throw.
    /// </summary>
    public async IAsyncEnumerable<SensorSnapshot> Watch(
        int intervalMs,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        int interval = ClampInterval(intervalMs);
        while (!cancellationToken.IsCancellationRequested)
        {
            yield return ReadOnce();

            bool cancelled = false;
            try
            {
                await _delay(interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            if (cancelled)
            {
                break;
            }
        }
    }

    /// <summary>
    /// The lines of `rktools sensors --watch`: "start", one "sample" per
    /// interval, then "end" once cancelled.
    /// </summary>
    public async IAsyncEnumerable<string> WatchLines(
        int intervalMs,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        int interval = ClampInterval(intervalMs);
        yield return SensorJson.SerializeStart(SensorIds, interval);
        await foreach (SensorSnapshot snapshot in Watch(interval, cancellationToken).ConfigureAwait(false))
        {
            yield return SensorJson.SerializeEvent(snapshot);
        }

        yield return SensorJson.SerializeEnd();
    }

    private static SensorReading ReadOne(ISensorSource source)
    {
        try
        {
            SensorReading reading = source.Read();
            if (reading is null)
            {
                return SensorReading.Unavailable(source);
            }

            if (reading.Status != SensorStatus.Ok || reading.Value is null || !double.IsFinite(reading.Value.Value))
            {
                // JSON has no NaN or infinity, and "unavailable" always carries null.
                return reading with { Value = null, Status = SensorStatus.Unavailable };
            }

            return reading;
        }
        catch (Exception)
        {
            return SensorReading.Unavailable(source);
        }
    }
}
