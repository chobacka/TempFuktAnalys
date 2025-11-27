using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using TempFuktAnalys.Data;
using TempFuktAnalys.Services;

namespace TempFuktAnalys
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("============================================");
            Console.WriteLine("  TempFukt Analysapplikation  ");
            Console.WriteLine("============================================\n");


            var connectionString = "Server=(localdb)\\mssqllocaldb;Database=TempFuktDB;Trusted_Connection=True;"; // <--- Database connection string

            var optionsBuilder = new DbContextOptionsBuilder<TempFuktContext>();
            optionsBuilder.UseSqlServer(connectionString);

            using (var context = new TempFuktContext(optionsBuilder.Options))
            {
                try
                {
                    // Anslut till befintlig databas ELLER skapa den automatiskt
                    Console.WriteLine("Kontrollerar databas...");

                    // EnsureCreated() skapar databasen OM den inte finns
                    bool wasCreated = context.Database.EnsureCreated();

                    if (wasCreated)
                    {
                        Console.WriteLine("  Databasen skapades automatiskt!\n");
                    }
                    else
                    {
                        Console.WriteLine("  Ansluten till befintlig TempFuktDB!\n");
                    }

                    var service = new DataService(context);

                    // Kontrollera om vi behöver importera data
                    int recordCount = context.WeatherData.Count();
                    if (recordCount == 0)
                    {
                        Console.WriteLine("Databasen är tom. Läser in CSV-data automatiskt...\n");

                        string csvPath = "TempFuktData.csv";

                        if (!System.IO.File.Exists(csvPath))
                        {
                            Console.WriteLine($"  ERROR: Hittar inte {csvPath}");
                            Console.WriteLine("Filen måste finnas i projektmappen för automatisk import.");
                            Console.WriteLine($"Nuvarande mapp: {Environment.CurrentDirectory}");
                            Console.WriteLine("\nTryck valfri tangent...");
                            Console.ReadKey();
                            return;
                        }

                        try
                        {
                            service.ImportCsvData(csvPath);
                            recordCount = context.WeatherData.Count();
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"  Fel vid CSV-import: {ex.Message}");
                            Console.WriteLine("\nTryck valfri tangent...");
                            Console.ReadKey();
                            return;
                        }
                    }

                    Console.WriteLine($"✓ Databasen innehåller {recordCount:N0} mätningar\n");

                    var firstDate = context.WeatherData.Min(w => w.Datum).Date;
                    var lastDate = context.WeatherData.Max(w => w.Datum).Date;
                    Console.WriteLine($"Data finns för: {firstDate:yyyy-MM-dd} till {lastDate:yyyy-MM-dd}\n");

                    // ===================================================================
                    // SÖKMÖJLIGHET: Ändra datum här för att söka på specifikt datum!
                    // ===================================================================
                    DateTime searchDate = firstDate; // <-- ÄNDRA HÄR!

                    // Exempel på datum du kan välja (vissa datum har inte data i databasen):
                    // DateTime searchDate = firstDate;                    // Första datumet
                    // DateTime searchDate = lastDate;                     // Sista datumet
                    // DateTime searchDate = new DateTime(2016, 10, 1);    // 1 oktober
                    // DateTime searchDate = new DateTime(2016, 11, 1);    // 1 november
                    // DateTime searchDate = firstDate.AddDays(10);        // 10 dagar efter start
                    // ===================================================================

                    // Visa analyserna
                    Console.WriteLine("\n" + new string('=', 60));
                    Console.WriteLine("  UTOMHUS-ANALYSER");
                    Console.WriteLine(new string('=', 60));

                    // 1. Medeltemperatur för datum (sökmöjlighet uppfylld)
                    Console.WriteLine($"\n1. Medeltemperatur för valt datum ({searchDate:yyyy-MM-dd}):");
                    service.ShowAverageTemperatureForDate(searchDate, indoor: false);

                    // 2. Varmaste dagar
                    service.ShowWarmestDays(indoor: false);

                    // 3. Torraste dagar
                    service.ShowDriestDays(indoor: false);

                    // 4. Mögelrisk
                    service.ShowMoldRisk(indoor: false);

                    Console.WriteLine("\n" + new string('=', 60));
                    Console.WriteLine("  INOMHUS-ANALYSER");
                    Console.WriteLine(new string('=', 60));

                    // Samma för inomhus
                    Console.WriteLine($"\n1. Medeltemperatur för valt datum ({searchDate:yyyy-MM-dd}):");
                    service.ShowAverageTemperatureForDate(searchDate, indoor: true);
                    service.ShowWarmestDays(indoor: true);
                    service.ShowDriestDays(indoor: true);
                    service.ShowMoldRisk(indoor: true);

                    Console.WriteLine("\n" + new string('=', 60));
                    Console.WriteLine("  METEOROLOGISKA SÄSONGER");
                    Console.WriteLine(new string('=', 60));

                    service.ShowAutumnDate();
                    service.ShowWinterDate();

                    Console.WriteLine("\n" + new string('=', 60));
                    Console.WriteLine(" Alla analyser klara!");
                    Console.WriteLine(new string('=', 60));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"\n  FEL: {ex.Message}");
                    Console.WriteLine("\nKontrollera:");
                    Console.WriteLine("1. Att SQL Server är igång");
                    Console.WriteLine("2. Att connection string är korrekt");
                    Console.WriteLine("3. Att databasen TempFuktDB finns och innehåller data");
                    Console.WriteLine($"\nDetaljerat fel:\n{ex}");
                }
            }

            Console.WriteLine("\nTryck valfri tangent för att avsluta...");
            Console.ReadKey();
        }
    }
}