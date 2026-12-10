using System.Text.Json;

namespace Valet;

internal sealed class JsonStore : IDisposable
{
    private readonly FileStream processLock;
    private readonly string path;
    private readonly string backup;
    private readonly string preserved;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public State Current { get; private set; }
    public bool RestoredBackup { get; }

    public JsonStore(string directory)
    {
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, "valet-local.json");
        backup = path + ".bak";
        preserved = path + ".previous";
        try
        {
            processLock = new FileStream(Path.Combine(directory, "valet-local.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new IOException("No se pudo bloquear el almacén local. Cierre otras instancias de Valet Experimental.", error);
        }

        try
        {
            try
            {
                Current = Read(path);
            }
            catch (Exception error) when (error is FileNotFoundException or JsonException)
            {
                if (error is FileNotFoundException && !File.Exists(backup))
                {
                    Current = State.Empty();
                }
                else
                {
                    try
                    {
                        Current = Read(backup);
                    }
                    catch (Exception backupError) when (backupError is FileNotFoundException or JsonException)
                    {
                        throw new IOException("El almacén local y su respaldo no se pueden leer. Se conservaron los archivos.", backupError);
                    }

                    Write(Current, File.Exists(path) ? preserved : null);
                    RestoredBackup = true;
                }
            }
        }
        catch
        {
            processLock.Dispose();
            throw;
        }
    }

    private static State Read(string file)
    {
        using var stream = File.OpenRead(file);
        var state = JsonSerializer.Deserialize<State>(stream);
        if (state is null || state.Spots is null || state.Visits is null ||
            state.Accounts is null || state.Approvals is null || state.Audit is null ||
            state.LoginFailures is null)
            throw new JsonException("Formato de datos incompleto.");
        if (state.Schema != 1)
            throw new IOException("La versión del almacén local no es compatible.");
        if (state.Accounts.Count > 0 && !state.Accounts.Any(account => account.Root && !account.Disabled))
            throw new JsonException("El almacén carece de administrador principal.");
        return state;
    }

    public State Copy() => Current with
    {
        Spots = [.. Current.Spots],
        Visits = [.. Current.Visits],
        Accounts = [.. Current.Accounts],
        Approvals = [.. Current.Approvals],
        Audit = [.. Current.Audit],
        LoginFailures = [.. Current.LoginFailures]
    };

    public void Commit(State next)
    {
        Write(next, backup);
        Current = next;
    }

    private void Write(State next, string? replaceBackup)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, next, Options);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
                File.Replace(temporary, path, replaceBackup);
            else
                File.Move(temporary, path);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public void Dispose() => processLock.Dispose();
}
