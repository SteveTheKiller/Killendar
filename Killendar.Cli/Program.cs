using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Killendar.Services;
using Microsoft.Data.Sqlite;

namespace Killendar.Cli
{
    public static class Program
    {
        private const string AgendaUsage = "killendar agenda <yyyy-MM-dd> <days 1..31> [--limit 1..100] [--database absolute.kcal]";
        private const string CreateUsage = "killendar create <json> (requires an open, unlocked Killendar; appointment-request-id-v1)";

        public static int Main(string[] args) => Run(args);

        internal static int Run(string[] args, string? pipeName = null)
        {
            if (args.Length > 1 && args[args.Length - 1] == "--json")
                args = args.Take(args.Length - 1).ToArray();
            if (args.Length >= 1 && (args[0] == "--help" || args[0] == "help"))
                return Help(args);
            if (args.Length == 2 && args[0] is "agenda" or "create" && args[1] is "--help" or "-h" or "-?" or "/?")
                return Help(["help", args[0]]);
            if (args.Length == 2 && args[0] == "create")
            {
                try
                {
                    var response = pipeName == null ? CalendarCommandPipe.Send(args[1]) : CalendarCommandPipe.Send(args[1], pipeName, null);
                    using var result = JsonDocument.Parse(response);
                    if (result.RootElement.TryGetProperty("error", out var error))
                    {
                        Console.Error.WriteLine(error.GetString());
                        return 1;
                    }
                    Console.WriteLine(response);
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return 1;
                }
            }
            if (args.Length < 3 || args[0] != "agenda"
                || !DateTime.TryParseExact(args[1], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var from)
                || !int.TryParse(args[2], out int days) || days < 1 || days > 31)
                return Usage(args.Length > 0 && args[0] == "create" ? CreateUsage : AgendaUsage);
            int limit = 50;
            string? database = null;
            for (int i = 3; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length) return Usage(AgendaUsage);
                if (args[i] == "--limit" && int.TryParse(args[i + 1], out int count) && count >= 1 && count <= 100)
                    limit = count;
                else if (args[i] == "--database" && Path.IsPathRooted(args[i + 1]))
                    database = args[i + 1];
                else return Usage(AgendaUsage);
            }
            try
            {
                if (database == null)
                {
                    CalendarCommandPipe.RequireAvailable(pipeName);
                    string request = new JsonObject { ["command"] = "agenda", ["date"] = args[1], ["days"] = days, ["limit"] = limit }.ToJsonString();
                    string response = pipeName == null ? CalendarCommandPipe.Send(request) : CalendarCommandPipe.Send(request, pipeName, null);
                    using var result = JsonDocument.Parse(response);
                    if (result.RootElement.ValueKind == JsonValueKind.Object && result.RootElement.TryGetProperty("error", out var error))
                    { Console.Error.WriteLine(error.GetString()); return 1; }
                    if (result.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Killendar returned an invalid agenda response.");
                    Console.WriteLine(response);
                    return 0;
                }
                var events = Agenda(database, from, days, limit);
                Console.WriteLine(JsonSerializer.Serialize(events, EngineJson.Plain.For<object[]>()));
                return 0;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 26 || ex.SqliteExtendedErrorCode == 26)
            {
                Console.Error.WriteLine("Killendar cannot open an encrypted or unreadable calendar. Unlock support is not available yet.");
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Killendar agenda failed: " + ex.Message);
                return 1;
            }
        }

        private static int Usage(string usage)
        {
            Console.Error.WriteLine("Usage: " + usage);
            return 2;
        }

        private static int Help(string[] args)
        {
            if (args.Length == 1)
            {
                Console.WriteLine(AgendaUsage);
                Console.WriteLine(CreateUsage);
                Console.WriteLine("Active-calendar agenda reads use the open, unlocked app (app-pipe-v1).");
                Console.WriteLine("Output is JSON by default; an optional trailing --json is accepted.");
                return 0;
            }
            if (args.Length == 2 && args[1] == "agenda")
            {
                Console.WriteLine(AgendaUsage);
                Console.WriteLine("Lists the appointments of the days from the given date, with repeats expanded, as JSON.");
                Console.WriteLine("--limit caps the items returned (default 50). --database reads another .kcal file instead of the active Killendar.");
                return 0;
            }
            if (args.Length == 2 && args[1] == "create")
            {
                Console.WriteLine(CreateUsage);
                Console.WriteLine("Adds an appointment, given as JSON with title, start and end, to the open Killendar.");
                return 0;
            }
            Console.Error.WriteLine("No help for \"" + string.Join(" ", args.Skip(1)) + "\". The commands are agenda and create.");
            return Usage(AgendaUsage + Environment.NewLine + CreateUsage);
        }

        public static object[] Agenda(string database, DateTime from, int days, int limit) =>
            AgendaQuery.Read(database, from, days, limit);

        public static object[] Agenda(EventStore store, DateTime from, int days, int limit) =>
            AgendaQuery.Read(store, from, days, limit);
    }
}
