using System.Net.Http;
using System.Text.Json;

namespace MetroCarpinteria.App.Services;

/// <param name="IsPaused">Si la app tiene que mostrar el aviso de pausa en vez de abrir.</param>
/// <param name="Message">Lo que se lee debajo del título. Nunca viene vacío.</param>
public sealed record RemoteStatus(bool IsPaused, string Message)
{
    public const string DefaultMessage =
        "No es una falla. Tus datos están guardados y no se tocaron.\n" +
        "Para reactivarla, comunicate con quien te instaló el programa.";

    public static RemoteStatus Open { get; } = new(false, DefaultMessage);
}

/// <summary>
/// El interruptor a distancia: un archivo en GitHub que dice si la app está pausada.
/// Se lee al abrir, y cambiarlo no requiere publicar una versión.
/// </summary>
/// <remarks>
/// <para>
/// El taller trabaja sin internet, así que no poder preguntar es lo normal y no un error.
/// En ese caso vale <b>lo último que se supo</b>: si estaba pausada sigue pausada, y si
/// nunca se pudo preguntar, abre. Un archivo mal escrito cuenta como no haber podido
/// preguntar: un error de tipeo no tiene que pausar a nadie ni reactivar a nadie.
/// </para>
/// <para>
/// Es un aviso, no un candado: el repositorio es público y los datos están en la máquina.
/// </para>
/// </remarks>
public sealed class RemoteStatusService
{
    /// <summary>
    /// Una rama aparte, con ese archivo y nada más: cambiar el estado no toca el código, y
    /// un merge no puede pausar ni reactivar la app por accidente.
    /// </summary>
    internal const string StatusUrl =
        "https://raw.githubusercontent.com/lovera2025/Carpinteria_App/estado/estado.json";

    /// <summary>Lo máximo que puede demorar el arranque esperando la respuesta.</summary>
    internal static readonly TimeSpan StartupWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// La descarga sigue de fondo más allá de la espera: con una conexión lenta, la
    /// respuesta que llegó tarde queda guardada y se aplica en la próxima apertura.
    /// </summary>
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(20);

    private const int MaxMessageLength = 400;

    private readonly AppPaths _paths;
    private readonly Func<CancellationToken, Task<string>> _download;

    /// <param name="download">Cómo se baja el archivo. Los tests la reemplazan para no salir a internet.</param>
    public RemoteStatusService(AppPaths paths, Func<CancellationToken, Task<string>>? download = null)
    {
        _paths = paths;
        _download = download ?? (token => DownloadAsync(StatusUrl, token));
    }

    /// <summary>
    /// El servicio para esta copia, o <c>null</c> si no corresponde consultar.
    /// </summary>
    /// <remarks>
    /// Compilada en Debug no pregunta: pausar el taller no puede dejar sin poder trabajar
    /// a quien tiene que arreglar la app. Para probar la pausa en desarrollo está la
    /// variable <c>METRO_ESTADO_URL</c>, que en Release no existe.
    /// </remarks>
    public static RemoteStatusService? ForThisCopy(AppPaths paths)
    {
#if DEBUG
        var url = Environment.GetEnvironmentVariable("METRO_ESTADO_URL");
        return string.IsNullOrWhiteSpace(url)
            ? null
            : new RemoteStatusService(paths, token => DownloadAsync(url, token));
#else
        return new RemoteStatusService(paths);
#endif
    }

    /// <summary>
    /// Pregunta el estado sin demorar el arranque más que <paramref name="wait"/>. No tira nunca.
    /// </summary>
    public RemoteStatus GetAtStartup(TimeSpan? wait = null)
    {
        try
        {
            // En otro hilo: esto se llama desde el de la interfaz y se lo espera, así que
            // una continuación que quisiera volver a él lo dejaría trabado.
            var refresh = Task.Run(RefreshAsync);

            if (refresh.Wait(wait ?? StartupWait) && refresh.Result is { } fresh)
            {
                return fresh;
            }

            var last = ReadSaved();
            LogService.Info(
                "RemoteStatus",
                last is null
                    ? "Sin respuesta y sin estado guardado: se abre normal."
                    : $"Sin respuesta: vale lo último que se supo ({Describe(last)}).");

            return last ?? RemoteStatus.Open;
        }
        catch (Exception ex)
        {
            LogService.Error("RemoteStatus", "Falló la consulta del estado; se abre normal", ex);
            return RemoteStatus.Open;
        }
    }

    /// <summary>Baja el estado y lo guarda. Devuelve <c>null</c> si no se pudo saber.</summary>
    private async Task<RemoteStatus?> RefreshAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(DownloadTimeout);
            var json = await _download(timeout.Token).ConfigureAwait(false);

            if (Parse(json) is not { } status)
            {
                LogService.Warning("RemoteStatus", "El archivo de estado está mal escrito; se ignora.");
                return null;
            }

            LogService.Info("RemoteStatus", $"Estado consultado: {Describe(status)}.");
            Save(status);
            return status;
        }
        catch (Exception ex)
        {
            LogService.Warning("RemoteStatus", $"No se pudo consultar el estado: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Lee <c>{ "pausada": true, "mensaje": "…" }</c>. Sin un <c>pausada</c> que sea
    /// verdadero o falso no hay nada que obedecer, y devuelve <c>null</c>.
    /// </summary>
    internal static RemoteStatus? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("pausada", out var paused)
                || paused.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            var message = root.TryGetProperty("mensaje", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()?.Trim()
                : null;

            if (string.IsNullOrEmpty(message))
            {
                message = RemoteStatus.DefaultMessage;
            }
            else if (message.Length > MaxMessageLength)
            {
                message = message[..MaxMessageLength] + "…";
            }

            return new RemoteStatus(paused.GetBoolean(), message);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private RemoteStatus? ReadSaved()
    {
        try
        {
            return File.Exists(_paths.RemoteStatusPath)
                ? Parse(File.ReadAllText(_paths.RemoteStatusPath))
                : null;
        }
        catch (Exception ex)
        {
            LogService.Warning("RemoteStatus", $"No se pudo leer el estado guardado: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Si no se puede guardar, igual vale lo que se acaba de consultar: solo se pierde el
    /// recuerdo para cuando no haya internet.
    /// </summary>
    private void Save(RemoteStatus status)
    {
        try
        {
            Directory.CreateDirectory(_paths.RootDirectory);

            var tempPath = _paths.RemoteStatusPath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(new
            {
                pausada = status.IsPaused,
                mensaje = status.Message
            }));
            File.Move(tempPath, _paths.RemoteStatusPath, overwrite: true);
        }
        catch (Exception ex)
        {
            LogService.Warning("RemoteStatus", $"No se pudo guardar el estado: {ex.Message}");
        }
    }

    private static async Task<string> DownloadAsync(string url, CancellationToken token)
    {
        using var client = new HttpClient();
        return await client.GetStringAsync(url, token).ConfigureAwait(false);
    }

    private static string Describe(RemoteStatus status) => status.IsPaused ? "pausada" : "abierta";
}
