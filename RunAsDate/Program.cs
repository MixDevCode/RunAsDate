using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace RunAsDate
{
    static class Program
    {
        // Valores predeterminados si no se especifican
        private const int DefaultDelayBefore = 0;
        private const int DefaultDelayAfter = 0;
        private const bool DefaultRunAsAdmin = false;
        private const bool DefaultMoveForward = true;
        private const bool DefaultImmediateMode = false;

        [STAThread]
        static async Task Main(string[] args)
        {
            try
            {
                if (args.Length == 0 || args.Contains("--help", StringComparer.OrdinalIgnoreCase) || args.Contains("-h", StringComparer.OrdinalIgnoreCase))
                {
                    ShowHelp();
                    return;
                }

                var arguments = ParseArguments(args);

                if (!arguments.TryGetValue("exePath", out string exePath) || string.IsNullOrWhiteSpace(exePath))
                {
                    Console.WriteLine("Error: El argumento --exePath es obligatorio.");
                    ShowHelp();
                    return;
                }

                if (!arguments.TryGetValue("fakeDate", out string fakeDateStr) || string.IsNullOrWhiteSpace(fakeDateStr))
                {
                    Console.WriteLine("Error: El argumento --fakeDate es obligatorio. Use formato YYYY-MM-DD o YYYY-MM-DD HH:MM:SS.");
                    ShowHelp();
                    return;
                }

                if (!File.Exists(exePath))
                {
                    Console.WriteLine($"Error: EXE no encontrado en la ruta: {exePath}");
                    return;
                }

                // --args=""
                arguments.TryGetValue("args", out string parameters);
                // --workingDir=""
                arguments.TryGetValue("workingDir", out string workingDir);
                // --delayBef="5"
                int delayBefore = GetArgumentValue(arguments, "delayBef", DefaultDelayBefore);
                // --delayAft="10"
                int restoreAfter = GetArgumentValue(arguments, "delayAft", DefaultDelayAfter);
                // --moveForward (solo la presencia de la bandera es 'true')
                bool moveForward = arguments.ContainsKey("moveForward") || DefaultMoveForward;
                // --immediate (solo la presencia de la bandera es 'true')
                bool immediateMode = arguments.ContainsKey("immediate") || DefaultImmediateMode;
                // --returnAfterSeconds="" (Para el campo ReturnAfterSeconds de la config, 0 por defecto)
                int returnAfterSeconds = GetArgumentValue(arguments, "returnAfterSeconds", 0);

                if (!DateTime.TryParse(fakeDateStr, out DateTime fakeDate))
                {
                    Console.WriteLine($"Error: Formato de fecha '{fakeDateStr}' inválido.");
                    return;
                }

                long filetimeUtc = FakeTimeConfig.DateTimeToFileTimeUtc(
                    DateTime.SpecifyKind(fakeDate, DateTimeKind.Local).ToUniversalTime()
                );

                var cfg = new FakeTimeConfig
                {
                    BaseFileTime = filetimeUtc,
                    Mode = 0,
                    MoveForward = moveForward ? 1 : 0,
                    ReturnAfterSeconds = returnAfterSeconds,
                    ImmediateMode = immediateMode ? 1 : 0
                };

                Console.WriteLine($"Iniciando {Path.GetFileName(exePath)} con tiempo falso...");

                await Injector.RunWithDelayAsync(
                    exePath,
                    parameters,
                    workingDir,
                    cfg,
                    delayBefore,
                    restoreAfter
                );

                Console.WriteLine("Proceso lanzado e inyectado correctamente.");
                Console.WriteLine($"Hora falsa: {fakeDate.ToShortDateString()} {fakeDate.ToShortTimeString()} | Modo inmediato: {cfg.ImmediateMode == 1}");
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n[ERROR]: {ex.Message}");
                Console.ResetColor();
                Environment.Exit(1);
            }
        }

        private static void ShowHelp()
        {
            Console.WriteLine("\nRunAsDate Delay - Utility para ejecutar programas con hora falsa (usando inyección DLL).");
            Console.WriteLine("--------------------------------------------------------------------------------------");
            Console.WriteLine("Uso: RunAsDate.exe --exePath=\"ruta\\a\\tu\\app.exe\" --fakeDate=\"2020-01-01\"");
            Console.WriteLine("\nArgumentos requeridos:");
            Console.WriteLine("  --exePath=\"...\"        Ruta completa al archivo EXE a ejecutar.");
            Console.WriteLine("  --fakeDate=\"...\"       Fecha y hora falsa (ej: 2024-06-01 10:00:00).");
            Console.WriteLine("\nArgumentos opcionales de Control:");
            Console.WriteLine("  --delayBef=\"<sec>\"     Retraso en segundos antes de activar la hora falsa (Default: 0).");
            Console.WriteLine("  --delayAft=\"<sec>\"     Retraso en segundos después de activar la hora falsa para volver al modo Real (si es > 0, llama a g_TimeMode=2). (Default: 0)");
            Console.WriteLine("  --returnAfterSeconds=\"<sec>\" (Config DLL) Segundos después de los cuales la DLL vuelve a la hora real automáticamente (0 = nunca). (Default: 0)");
            Console.WriteLine("\nArgumentos opcionales de Configuración:");
            Console.WriteLine("  --args=\"...\"           Argumentos para el programa EXE.");
            Console.WriteLine("  --workingDir=\"...\"     Directorio de trabajo (Default: Directorio del EXE).");
            Console.WriteLine("  --runAsAdmin           Si está presente, intenta iniciar el EXE como Administrador.");
            Console.WriteLine("  --moveForward          Si está presente, la hora falsa avanza en paralelo a la real (Default: SÍ).");
            Console.WriteLine("  --immediate            Si está presente, la DLL aplica la hora falsa desde el primer Get* (Default: NO).");
        }

        private static Dictionary<string, string> ParseArguments(string[] args)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var arg in args)
            {
                if (arg.StartsWith("--"))
                {
                    string cleanArg = arg.Substring(2);
                    string[] parts = cleanArg.Split(new[] { '=' }, 2);

                    string key = parts[0].Trim();
                    string value = (parts.Length > 1) ? parts[1].Trim('\"') : null;

                    if (string.IsNullOrWhiteSpace(value) && parts.Length == 1)
                    {
                        dict[key] = string.Empty;
                    }
                    else if (!string.IsNullOrWhiteSpace(value))
                    {
                        dict[key] = value;
                    }
                }
            }
            return dict;
        }

        private static int GetArgumentValue(Dictionary<string, string> arguments, string key, int defaultValue)
        {
            if (arguments.TryGetValue(key, out string valueStr) && !string.IsNullOrWhiteSpace(valueStr))
            {
                if (int.TryParse(valueStr, out int value))
                {
                    return value;
                }
                Console.WriteLine($"Advertencia: Valor inválido para --{key}. Usando el valor predeterminado ({defaultValue}).");
            }
            return defaultValue;
        }
    }
}