using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Protocol;
using Sc.Game.Telemetry.V1;

namespace Tests.Unit.Services.Telemetry;

internal enum TelemetryMockStreamEnd
{
    Abort,
    Hang
}

internal sealed record TelemetryMockOptions
{
    public IReadOnlyList<TelemetryStreamResponse> Frames { get; init; } = [];
    public TimeSpan FrameInterval { get; init; } = TimeSpan.FromMilliseconds(20);
    public TelemetryMockStreamEnd AfterFrames { get; init; } = TelemetryMockStreamEnd.Hang;
    public string? Passphrase { get; init; }
    public IReadOnlyList<GameAction> Actions { get; init; } = [];
    public StatusCode? DiscoveryFailure { get; init; }
    public ActionStatus TriggerResult { get; init; } = ActionStatus.Ok;
}

internal sealed record TelemetryMockTrigger(string ActionName);

internal sealed record TelemetryMockCounters(
    long RejectedCalls,
    IReadOnlyList<DateTimeOffset> DiscoveryCalls,
    IReadOnlyList<TelemetryMockTrigger> Triggers);

// Adapted from ROBdk97/star-citizen-local-telemetry, Copyright (c) 2026 ROBdk97, MIT license.
internal sealed class TelemetryMockServer : IAsyncDisposable
{
    private const string ServicePath = "/sc.game.telemetry.v1.GameTelemetryService/";
    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<DateTimeOffset> _discoveries = [];
    private readonly List<TelemetryMockTrigger> _triggers = [];
    private TelemetryMockOptions _options;
    private WebApplication? _app;
    private long _rejectedCalls;

    private TelemetryMockServer(TelemetryMockOptions options) => _options = Copy(options);

    public Uri Address { get; private set; } = null!;

    public TelemetryMockCounters Counters
    {
        get
        {
            lock (_gate)
            {
                return new(_rejectedCalls, _discoveries.ToArray(), _triggers.ToArray());
            }
        }
    }

    public static async Task<TelemetryMockServer> StartAsync(TelemetryMockOptions options)
    {
        TelemetryMockServer server = new(options);
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
        server._app = builder.Build();
        foreach (string method in new[] { "TelemetryStream", "ListTriggerableActions", "TriggerGameAction" })
        {
            server._app.MapPost(ServicePath + method, new RequestDelegate(context => server.HandleAsync(method, context)));
        }

        try
        {
            await server._app.StartAsync().ConfigureAwait(false);
            server.Address = new Uri(server._app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.Single());
            return server;
        }
        catch
        {
            await server.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public void Configure(TelemetryMockOptions options)
    {
        lock (_gate)
        {
            _options = Copy(options);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_app != null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
        }
        _stop.Dispose();
    }

    private async Task HandleAsync(string method, HttpContext context)
    {
        context.Response.ContentType = "application/grpc";
        context.Response.DeclareTrailer("grpc-status");
        context.Response.DeclareTrailer("grpc-message");
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, _stop.Token);
        CancellationToken token = lifetime.Token;
        StatusCode status = StatusCode.OK;
        string message = "";
        try
        {
            Admit(context);
            byte[] request = await ReadRequestAsync(context.Request.Body, token).ConfigureAwait(false);
            TelemetryMockOptions options;
            lock (_gate)
            {
                options = _options;
            }

            if (method == "TelemetryStream")
            {
                TelemetryStreamRequest.Parser.ParseFrom(request);
                await StreamAsync(context, options, token).ConfigureAwait(false);
            }
            else if (method == "ListTriggerableActions")
            {
                ListTriggerableActionsRequest.Parser.ParseFrom(request);
                lock (_gate)
                {
                    _discoveries.Add(DateTimeOffset.UtcNow);
                }
                if (options.DiscoveryFailure is StatusCode failure)
                {
                    throw new RpcException(new Status(failure, "Simulated discovery failure."));
                }

                ListTriggerableActionsResponse response = new();
                response.Actions.Add(options.Actions.Select(action => new TriggerableAction
                {
                    ActionName = action.Name,
                    Category = action.Category,
                    Holdable = action.Holdable
                }));
                await WriteAsync(context, response.ToByteArray(), token).ConfigureAwait(false);
            }
            else
            {
                TriggerGameActionRequest action = TriggerGameActionRequest.Parser.ParseFrom(request);
                lock (_gate)
                {
                    _triggers.Add(new(action.ActionName));
                }
                TriggerGameActionResponse response = new() { Status = (TriggerGameActionStatus)(int)options.TriggerResult };
                await WriteAsync(context, response.ToByteArray(), token).ConfigureAwait(false);
            }
        }
        catch (RpcException error)
        {
            status = error.StatusCode;
            message = error.Status.Detail;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (IOException) when (token.IsCancellationRequested)
        {
            return;
        }

        context.Response.AppendTrailer("grpc-status", ((int)status).ToString(CultureInfo.InvariantCulture));
        if (message.Length != 0)
        {
            context.Response.AppendTrailer("grpc-message", Uri.EscapeDataString(message));
        }
    }

    private void Admit(HttpContext context)
    {
        lock (_gate)
        {
            if (_options.Passphrase == null || context.Request.Headers.Authorization.ToString() == "Bearer " + _options.Passphrase)
            {
                return;
            }
            _rejectedCalls++;
        }
        throw new RpcException(new Status(StatusCode.Unauthenticated, "The mock rejected authentication."));
    }

    private async Task StreamAsync(HttpContext context, TelemetryMockOptions options, CancellationToken token)
    {
        int index = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Admit(context);
            if (index >= options.Frames.Count)
            {
                if (options.AfterFrames == TelemetryMockStreamEnd.Abort)
                {
                    throw new RpcException(new Status(StatusCode.Unavailable, "Simulated stream failure."));
                }
                await Task.Delay(20, token).ConfigureAwait(false);
                continue;
            }

            await WriteAsync(context, options.Frames[index++].ToByteArray(), token).ConfigureAwait(false);
            if (options.FrameInterval > TimeSpan.Zero)
            {
                await Task.Delay(options.FrameInterval, token).ConfigureAwait(false);
            }
        }
    }

    private static async Task<byte[]> ReadRequestAsync(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[5];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(1));
        if (header[0] != 0 || length > TelemetryCapture.DefaultMaximumRecordBytes)
        {
            throw new InvalidDataException("Unsupported compression or oversized mock request.");
        }
        byte[] payload = new byte[(int)length];
        await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        return payload;
    }

    private static async Task WriteAsync(HttpContext context, byte[] payload, CancellationToken token)
    {
        byte[] header = new byte[5];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(1), (uint)payload.Length);
        await context.Response.Body.WriteAsync(header, token).ConfigureAwait(false);
        await context.Response.Body.WriteAsync(payload, token).ConfigureAwait(false);
        await context.Response.Body.FlushAsync(token).ConfigureAwait(false);
    }

    private static TelemetryMockOptions Copy(TelemetryMockOptions options) => options with
    {
        Frames = options.Frames.Select(frame => frame.Clone()).ToArray(),
        Actions = options.Actions.ToArray()
    };
}
