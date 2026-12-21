namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryRuleSequenceExecutor
{
    private int _running;

    internal bool IsRunning => Volatile.Read(ref _running) != 0;

    internal async Task<bool> ExecuteAsync(TelemetryRuleSequence sequence,
        Func<TelemetryRuleActionStep, CancellationToken, Task<bool>> execute, CancellationToken token)
    {
        if (!sequence.Valid || sequence.Steps.Length is 0 or > 8 ||
            sequence.Steps.Any(step => step.Type is not ("function" or "telemetry") ||
                string.IsNullOrWhiteSpace(step.Value) || step.DelayMs is < 0 or > 2000) ||
            Interlocked.CompareExchange(ref _running, 1, 0) != 0) return false;
        try
        {
            foreach (TelemetryRuleActionStep step in sequence.Steps)
            {
                token.ThrowIfCancellationRequested();
                if (step.DelayMs > 0) await Task.Delay(step.DelayMs, token).ConfigureAwait(false);
                if (!await execute(step, token).ConfigureAwait(false)) return false;
            }
            return true;
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }
}
