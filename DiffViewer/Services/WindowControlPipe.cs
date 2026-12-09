using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace DiffViewer.Services;

/// <summary>Local command channel for one running DiffViewer process.</summary>
internal static class WindowControlPipe
{
    private static readonly string Prefix = $"DiffViewer.{WindowsIdentity.GetCurrent().User!.Value}.";
    private static readonly UTF8Encoding Encoding = new(false);
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private sealed record Reply(bool Success, JsonElement Value);

    public static async Task ListenAsync(WindowCommands commands, Dispatcher dispatcher, CancellationToken shutdown)
    {
        using var pipe = new NamedPipeServerStream(Prefix + Environment.ProcessId,
            PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options);
        try
        {
            while (!shutdown.IsCancellationRequested)
            {
                await pipe.WaitForConnectionAsync(shutdown).ConfigureAwait(false);
                try
                {
                    using var reader = new StreamReader(pipe, Encoding, leaveOpen: true);
                    using var writer = new StreamWriter(pipe, Encoding, leaveOpen: true);
                    Reply reply;
                    try
                    {
                        using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
                        readTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                        var line = await reader.ReadLineAsync(readTimeout.Token).ConfigureAwait(false);
                        if (line is null) continue;
                        var args = JsonSerializer.Deserialize<string[]>(line);
                        if (args is null || args.Any(argument => argument is null))
                            throw new ArgumentException("Expected an array of command arguments.");
                        var operation = dispatcher.InvokeAsync(() => commands.ExecuteAsync(args, shutdown),
                            DispatcherPriority.Normal, shutdown);
                        var result = await operation.Task.Unwrap().ConfigureAwait(false);
                        reply = new Reply(true, JsonSerializer.SerializeToElement(result));
                    }
                    catch (Exception error) when (!shutdown.IsCancellationRequested)
                    {
                        reply = new Reply(false, JsonSerializer.SerializeToElement(error.Message));
                    }
                    await writer.WriteLineAsync(JsonSerializer.Serialize(reply)).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // A terminal can close before it reads the answer. Accept the next client.
                }
                finally
                {
                    pipe.Disconnect();
                }
            }
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
    }

    public static async Task<int> RunClientAsync(string[] args)
    {
        if (args is [] or ["help"] or ["--help"])
        {
            Console.WriteLine("""
                DiffViewer --control list
                DiffViewer --control <pid> <command>

                status | files | filter [text] | select <path> [layer] | refresh | capture <new.png>
                next [change|file|section] | previous [change|file|section]
                back | forward | refs | commits <branch-or-sha> [after-sha]
                side left|right <commit-ish|WORKING>
                compare --repo <path> --left <ref> --right <ref> [--file <path>]
                theme light|dark | zoom in|out|reset|<size> | view split|inline
                settings get [key] | settings set <key> <value>
                dialog left|right|settings|new|shortcuts|close
                update status|accept|later|skip
                """);
            return 0;
        }

        try
        {
            if (args is ["list"])
            {
                var windows = Directory.EnumerateFiles(@"\\.\pipe\")
                    .Select(Path.GetFileName)
                    .Where(name => name is not null && name.StartsWith(Prefix, StringComparison.Ordinal))
                    .Select(name => name![Prefix.Length..])
                    .Where(id => int.TryParse(id, out _))
                    .Select(id => int.Parse(id, CultureInfo.InvariantCulture))
                    .Order()
                    .ToArray();
                Console.WriteLine(JsonSerializer.Serialize(windows));
                return 0;
            }
            if (args.Length < 2 || !int.TryParse(args[0], out int pid) || pid <= 0)
                throw new ArgumentException("Specify a window PID and command. Use --control list to find running windows.");

            using var pipe = new NamedPipeClientStream(".", Prefix + pid, PipeDirection.InOut,
                Options, TokenImpersonationLevel.Identification);
            if (args is [_, "capture", var path])
                args[2] = Path.GetFullPath(path);
            await pipe.ConnectAsync(3000).ConfigureAwait(false);
            using (var writer = new StreamWriter(pipe, Encoding, leaveOpen: true))
                await writer.WriteLineAsync(JsonSerializer.Serialize(args[1..])).ConfigureAwait(false);
            using var reader = new StreamReader(pipe, Encoding, leaveOpen: true);
            var line = await reader.ReadLineAsync().ConfigureAwait(false);
            var reply = line is null ? null : JsonSerializer.Deserialize<Reply>(line);
            if (reply is null) throw new IOException("The window closed before it replied.");
            if (!reply.Success) throw new InvalidOperationException(reply.Value.GetString());
            Console.WriteLine(reply.Value.GetRawText());
            return 0;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or JsonException)
        {
            Console.Error.WriteLine(error is TimeoutException
                ? "Could not connect to the window. Run --control list to check its PID."
                : error.Message);
            return 1;
        }
    }
}
