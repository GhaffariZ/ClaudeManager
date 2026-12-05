using System.IO.Pipes;

namespace ClaudeManager;

internal static class SingleInstanceIpc
{
    private const string PipeName = "ClaudeManager.Activate.Pipe";

    public static void SignalExistingInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(800);
            client.WriteByte(1);
            client.Flush();
        }
        catch
        {
            // Ignore if existing instance is closing
        }
    }

    public static void StartActivationListener(Action onActivate, CancellationToken cancellationToken)
    {
        _ = Task.Run(async () =>
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                    _ = server.ReadByte();
                    onActivate();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(500, cancellationToken).ConfigureAwait(false);
                }
            }
        }, cancellationToken);
    }
}
