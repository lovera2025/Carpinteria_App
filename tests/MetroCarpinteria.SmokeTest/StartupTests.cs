using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using MetroCarpinteria.App.Services;
using Microsoft.Data.Sqlite;

namespace MetroCarpinteria.SmokeTest;

/// <summary>
/// Lo que pasa cuando el arranque no puede completarse.
/// <para>
/// Antes, un fallo en <c>AppHost.Initialize()</c> dejaba todas las propiedades estáticas en
/// null, pero la ventana principal abría igual porque <c>StartupUri</c> no consulta a nadie.
/// El resultado era una cascada de <c>NullReferenceException</c> donde el error original
/// nunca aparecía. Estos tests fijan el contrato que evita ese estado.
/// </para>
/// </summary>
internal static class StartupTests
{
    public static void Run(Action<string, Action> run)
    {
        run("Arranque: un fallo deja AppHost marcado como no listo", () =>
        {
            var root = NewTempRoot();
            try
            {
                AppHost.ResetForTests();

                // Un archivo donde va la carpeta de datos: crear el directorio falla.
                Directory.CreateDirectory(root);
                File.WriteAllText(Path.Combine(root, "data"), "no soy una carpeta");

                Assert.Throws<Exception>(
                    () => AppHost.Initialize(new AppPaths(root)),
                    string.Empty);

                Assert.False(AppHost.IsReady, "IsReady tenía que quedar en false tras el fallo.");
            }
            finally
            {
                AppHost.ResetForTests();
                TryDelete(root);
            }
        });

        run("Arranque: una base de una versión más nueva corta el arranque", () =>
        {
            var root = NewTempRoot();
            try
            {
                var paths = new AppPaths(root);
                paths.EnsureDirectories();

                AppHost.ResetForTests();
                AppHost.Initialize(paths);
                AppHost.ResetForTests();

                // Simula una base escrita por una versión futura de la app.
                SetUserVersion(paths.DatabasePath, SchemaMigrator.LatestVersion + 5);

                var migrator = new SchemaMigrator(paths.DatabasePath);
                var error = Assert.Throws<SchemaTooNewException>(
                    () => migrator.MigrateToLatest(),
                    "versión más nueva");

                Assert.Equal(error.FileVersion, SchemaMigrator.LatestVersion + 5, "versión leída del archivo");
                Assert.Equal(error.SupportedVersion, SchemaMigrator.LatestVersion, "versión soportada");
            }
            finally
            {
                AppHost.ResetForTests();
                TryDelete(root);
            }
        });

        run("Log: se escribe, tiene el mensaje y no tira si el disco falla", () =>
        {
            var root = NewTempRoot();
            try
            {
                LogService.Bootstrap(root);

                Assert.NotNull(LogService.CurrentFile, "el log tenía que quedar apuntando a un archivo");
                LogService.Error("PruebaDeLog", "algo salió mal", new InvalidOperationException("detalle"));

                var content = File.ReadAllText(LogService.CurrentFile!);
                Assert.True(content.Contains("PruebaDeLog"), "faltaba el contexto en el log.");
                Assert.True(content.Contains("algo salió mal"), "faltaba el mensaje en el log.");
                Assert.True(content.Contains("detalle"), "faltaba el detalle de la excepción.");
                Assert.True(content.Contains("[ERR]"), "faltaba el nivel en el log.");
            }
            finally
            {
                // Deja el logger apuntando a la carpeta real para el resto de la corrida.
                LogService.Bootstrap();
                TryDelete(root);
            }
        });

        run("Log: preparar la carpeta nunca tira", () =>
        {
            // Un logger que tira excepciones es peor que no tener logger: rompería
            // justo el flujo que se estaba tratando de registrar.
            LogService.Bootstrap("\0ruta::invalida");
            LogService.Info("PruebaDeLog", "esto no tiene que romper nada");

            LogService.Bootstrap();
        });

        run("Pausa: obedece al archivo, y reactivar la abre", () => WithTempPaths(paths =>
        {
            var paused = Answering(paths, """{ "pausada": true, "mensaje": "Volvemos el lunes." }""").GetAtStartup();
            Assert.True(paused.IsPaused, "el archivo dice pausada y la app abrió igual.");
            Assert.Equal(paused.Message, "Volvemos el lunes.", "el mensaje sale del archivo");

            var open = Answering(paths, """{ "pausada": false }""").GetAtStartup();
            Assert.False(open.IsPaused, "se reactivó y siguió pausada.");

            // Lo que no puede pasar es que el recuerdo de la pausa le gane a la reactivación.
            Assert.False(Offline(paths).GetAtStartup().IsPaused, "reactivada, sin internet tiene que seguir abierta.");
        }));

        run("Pausa: sin internet vale lo último que se supo", () => WithTempPaths(paths =>
        {
            Assert.False(
                Offline(paths).GetAtStartup().IsPaused,
                "sin haber podido preguntar nunca, la app tiene que abrir: el taller trabaja sin internet.");

            Answering(paths, """{ "pausada": true, "mensaje": "Volvemos el lunes." }""").GetAtStartup();

            var offline = Offline(paths).GetAtStartup();
            Assert.True(offline.IsPaused, "cortar internet no puede reactivar la app.");
            Assert.Equal(offline.Message, "Volvemos el lunes.", "y se recuerda también el mensaje");
        }));

        run("Pausa: un archivo mal escrito no pausa ni reactiva", () => WithTempPaths(paths =>
        {
            string[] broken =
            [
                "", "404: Not Found", "{", "[]", "null", "true", "{}",
                """{ "pausada": "true" }""", """{ "pausada": 1 }""", """{ "pausada": null }"""
            ];

            foreach (var json in broken)
            {
                Assert.False(Answering(paths, json).GetAtStartup().IsPaused, $"«{json}» no puede pausar la app.");
            }

            Answering(paths, """{ "pausada": true }""").GetAtStartup();

            foreach (var json in broken)
            {
                Assert.True(Answering(paths, json).GetAtStartup().IsPaused, $"«{json}» no puede reactivar la app.");
            }

            // Y si lo que se rompe es la copia guardada, se abre: es como no saber nada.
            File.WriteAllText(paths.RemoteStatusPath, "{ roto");
            Assert.False(Offline(paths).GetAtStartup().IsPaused, "con el recuerdo ilegible tiene que abrir.");
        }));

        run("Pausa: sin mensaje, o con uno vacío, dice el de siempre", () =>
        {
            foreach (var json in new[]
                     {
                         """{ "pausada": true }""", """{ "pausada": true, "mensaje": "  " }""",
                         """{ "pausada": true, "mensaje": 5 }"""
                     })
            {
                Assert.Equal(
                    RemoteStatusService.Parse(json)?.Message,
                    RemoteStatus.DefaultMessage,
                    $"el aviso no puede quedar mudo con {json}");
            }
        });

        run("Pausa: una conexión lenta no demora el arranque, y queda para la próxima", () => WithTempPaths(paths =>
        {
            var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var slow = new RemoteStatusService(paths, _ => answer.Task);

            var clock = Stopwatch.StartNew();
            var first = slow.GetAtStartup(TimeSpan.FromMilliseconds(100));

            Assert.False(first.IsPaused, "sin respuesta y sin nada guardado tiene que abrir.");
            Assert.True(
                clock.Elapsed < RemoteStatusService.StartupWait,
                $"tenía que dejar de esperar, y tardó {clock.Elapsed.TotalSeconds:0.0} s.");

            answer.SetResult("""{ "pausada": true }""");

            Assert.True(
                SpinWait.SpinUntil(() => File.Exists(paths.RemoteStatusPath), TimeSpan.FromSeconds(5)),
                "la respuesta que llegó tarde tenía que quedar guardada.");
            Assert.True(Offline(paths).GetAtStartup().IsPaused, "y aplicarse en la apertura siguiente.");
        }));

        run("Pausa: se lee de la rama «estado» del repositorio", () =>
        {
            // Si esta dirección cambia, las copias instaladas dejan de enterarse: ni se
            // pausan ni se reactivan, y no hay ningún error a la vista.
            Assert.Equal(
                RemoteStatusService.StatusUrl,
                "https://raw.githubusercontent.com/lovera2025/Carpinteria_App/estado/estado.json",
                "dirección del interruptor");
        });

        run("Pausa: ninguna versión se publica sin el candado", () =>
        {
            // La publicación corre esta suite en Release antes de empaquetar, así que si
            // alguien saca la consulta o la deja para después de abrir la base, no sale.
#if !DEBUG
            Assert.NotNull(
                RemoteStatusService.ForThisCopy(new AppPaths(NewTempRoot())),
                "la versión que se publica tiene que consultar siempre");
#endif
            var startup = File.ReadAllText(AppSourcePath());
            var pause = startup.IndexOf("if (ShowPausedIfNeeded(", StringComparison.Ordinal);
            var open = startup.IndexOf("AppHost.Initialize();", StringComparison.Ordinal);

            Assert.True(pause >= 0, "el arranque dejó de preguntar si la app está pausada.");
            Assert.True(open > pause, "hay que preguntar antes de abrir la base, no después.");
        });

        run("Pausa: mirar si la configuración se lee no la toca", () => WithTempPaths(paths =>
        {
            Assert.True(SettingsService.CanRead(paths), "sin archivo se puede arrancar con lo recomendado.");
            Assert.False(File.Exists(paths.SettingsPath), "y preguntar no puede crearlo.");

            Directory.CreateDirectory(paths.RootDirectory);
            File.WriteAllText(paths.SettingsPath, "{ roto");

            Assert.False(SettingsService.CanRead(paths), "un archivo partido no se puede leer.");
            Assert.Equal(File.ReadAllText(paths.SettingsPath), "{ roto", "el archivo tiene que quedar como estaba");
        }));
    }

    private static string AppSourcePath([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(thisFile)!, "..", "..", "src", "MetroCarpinteria.App", "App.xaml.cs"));

    private static RemoteStatusService Answering(AppPaths paths, string json) =>
        new(paths, _ => Task.FromResult(json));

    private static RemoteStatusService Offline(AppPaths paths) =>
        new(paths, _ => throw new System.Net.Http.HttpRequestException("sin internet"));

    private static void WithTempPaths(Action<AppPaths> test)
    {
        var root = NewTempRoot();
        try
        {
            test(new AppPaths(root));
        }
        finally
        {
            TryDelete(root);
        }
    }

    private static string NewTempRoot() =>
        Path.Combine(Path.GetTempPath(), $"MetroCarpinteriaStartup_{Guid.NewGuid():N}");

    private static void SetUserVersion(string databasePath, int version)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA user_version = {version};";
        command.ExecuteNonQuery();
        SqliteConnection.ClearAllPools();
    }

    private static void TryDelete(string path)
    {
        try
        {
            SqliteConnection.ClearAllPools();

            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Carpeta temporal: si queda tomada, la limpia el sistema.
        }
    }
}
