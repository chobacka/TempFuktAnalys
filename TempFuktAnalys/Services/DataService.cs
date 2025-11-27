using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CsvHelper;
using CsvHelper.Configuration;
using TempFuktAnalys.Data;

namespace TempFuktAnalys.Services
{
    /// Service för att göra analyser på väderdata

    public class DataService
    {
        private readonly TempFuktContext _context;

        public DataService(TempFuktContext context)
        {
            _context = context;
        }

        /// Importerar CSV-fil till databasen automatiskt
        /// 
        /// ALGORITM: Rad-för-rad parsing med validering och batch-insert
        /// 
        /// VAL AV APPROACH:
        /// 1. CsvHelper bibliotek - robust CSV-parsing som hanterar edge cases
        /// 2. InvariantCulture - kritiskt för decimal-parsing (CSV har punkt, ej komma)
        /// 3. Batch-insert (5000 rader åt gången) - balans mellan minne och prestanda
        /// 
        /// DATASTRUKTUR:
        /// - List<WeatherData> för mellanslagring (dynamisk storlek, snabb access)
        /// - Batch-storlek 5000: Tillräckligt stor för prestanda, tillräckligt liten för minne
        /// 
        /// FELHANTERING:
        /// - try-catch per rad så en dålig rad inte stoppar hela importen
        /// - Räknar fel för loggning men fortsätter
        /// - Validerar datum innan insert
        /// 
        /// PRESTANDA:
        /// - AddRange() istället för många Add() - färre databas-roundtrips
        /// - SaveChanges() per batch istället för per rad - mycket snabbare
        /// - Progress-utskrift varje 10000:e rad för användarfeedback
        /// 
        /// TIDSKOMPLEXITET: O(n) där n = antal rader i CSV

        public void ImportCsvData(string filePath)
        {
            Console.WriteLine("Läser in CSV-fil...");

            var weatherDataList = new List<Models.WeatherData>();
            int lineCount = 0;
            int errorCount = 0;

            try
            {
                var config = new CsvConfiguration(CultureInfo.InvariantCulture)
                {
                    HasHeaderRecord = true,
                    Delimiter = ",",
                    BadDataFound = null,
                    MissingFieldFound = null
                };

                using (var reader = new StreamReader(filePath))
                using (var csv = new CsvReader(reader, config))
                {
                    csv.Read();
                    csv.ReadHeader();

                    while (csv.Read())
                    {
                        lineCount++;

                        if (lineCount % 10000 == 0)
                        {
                            Console.WriteLine($"  Läst {lineCount} rader...");
                        }

                        try
                        {
                            // CSV har 4 kolumner: Datum, Plats, Temp, Luftfuktighet
                            var dateStr = csv.GetField<string>(0)?.Trim();      // Datum (med tid)
                            var location = csv.GetField<string>(1)?.Trim();     // Plats
                            var tempStr = csv.GetField<string>(2)?.Trim();      // Temp
                            var humidityStr = csv.GetField<string>(3)?.Trim();  // Luftfuktighet

                            if (string.IsNullOrWhiteSpace(dateStr) ||
                                string.IsNullOrWhiteSpace(location))
                            {
                                errorCount++;
                                continue;
                            }

                            // Parsa datum (innehåller både datum och tid)
                            if (DateTime.TryParse(dateStr, CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out var datetime))
                            {
                                var weatherData = new Models.WeatherData
                                {
                                    Datum = datetime,
                                    Plats = location
                                };

                                // Parsa temperatur
                                if (!string.IsNullOrWhiteSpace(tempStr))
                                {
                                    // Ersätt unicode minus om det finns
                                    tempStr = tempStr.Replace("−", "-");

                                    if (double.TryParse(tempStr, NumberStyles.Any,
                                        CultureInfo.InvariantCulture, out var temp))
                                    {
                                        weatherData.Temp = temp;
                                    }
                                }

                                // Parsa luftfuktighet
                                if (!string.IsNullOrWhiteSpace(humidityStr))
                                {
                                    if (int.TryParse(humidityStr, NumberStyles.Any,
                                        CultureInfo.InvariantCulture, out var humidity))
                                    {
                                        weatherData.Luftfuktighet = humidity;
                                    }
                                }

                                weatherDataList.Add(weatherData);
                            }
                            else
                            {
                                errorCount++;
                            }
                        }
                        catch
                        {
                            errorCount++;
                        }
                    }
                }

                Console.WriteLine($"\nLäst {lineCount} rader, {errorCount} fel");
                Console.WriteLine($"Sparar {weatherDataList.Count} rader till databasen...");

                // Spara i batchar för prestanda
                int batchSize = 5000;
                int totalSaved = 0;

                for (int i = 0; i < weatherDataList.Count; i += batchSize)
                {
                    var batch = weatherDataList.Skip(i).Take(batchSize).ToList();
                    _context.WeatherData.AddRange(batch);
                    _context.SaveChanges();
                    totalSaved += batch.Count;
                    Console.WriteLine($"  Sparat {totalSaved}/{weatherDataList.Count} rader...");
                }

                Console.WriteLine($" {weatherDataList.Count} rader importerade!\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n FEL vid CSV-import: {ex.Message}");
                throw;
            }
        }


        /// Medeltemperatur för specifikt datum

        public void ShowAverageTemperatureForDate(DateTime date, bool indoor)
        {
            var targetDate = date.Date; // Bara datumdelen

            var data = indoor ?
                _context.WeatherData.Where(w => w.Datum.Date == targetDate && (w.Plats == "Inne" || w.Plats == "Vardagsrum") && w.Temp.HasValue) :
                _context.WeatherData.Where(w => w.Datum.Date == targetDate && (w.Plats == "Ute" || w.Plats == "Balkong") && w.Temp.HasValue);

            if (!data.Any())
            {
                Console.WriteLine($"Ingen data för {date:yyyy-MM-dd}");
                return;
            }

            var avg = data.Average(w => w.Temp.Value);
            var min = data.Min(w => w.Temp.Value);
            var max = data.Max(w => w.Temp.Value);

            Console.WriteLine($"Datum: {date:yyyy-MM-dd} ({(indoor ? "Inne" : "Ute")})");
            Console.WriteLine($"  Medeltemperatur: {avg:F1}°C");
            Console.WriteLine($"  Min: {min:F1}°C, Max: {max:F1}°C");
            Console.WriteLine($"  Antal mätningar: {data.Count()}");
        }


        /// Sorterar dagar efter medeltemperatur (varmaste till kallaste)
        /// 
        /// ALGORITM: Använder LINQ GroupBy för aggregering
        /// VAL AV DATASTRUKTUR: List<anonymous type> för mellanslagring
        /// 
        /// MOTIVERING:
        /// - GroupBy grupperar alla mätningar per datum (effektivt för stora dataset)
        /// - Average() beräknar medeltemperatur per grupp (SQL gör beräkningen)
        /// - OrderByDescending() sorterar i databas-lager (snabbare än i minnet)
        /// - ToList() materialiserar resultatet (hämtar bara aggregerad data, inte alla rader)
        /// 
        /// TIDSKOMPLEXITET: O(n) för gruppering + O(k log k) för sortering där k = antal dagar
        /// ALTERNATIV ÖVERVÄGDA:
        /// - Manuell loop: Mer kod, svårare att underhålla
        /// - Dictionary: Fungerar men LINQ är mer läsbart och SQL-optimerat

        public void ShowWarmestDays(bool indoor, int top = 5)
        {
            var query = indoor ?
                _context.WeatherData.Where(w => (w.Plats == "Inne" || w.Plats == "Vardagsrum") && w.Temp.HasValue) :
                _context.WeatherData.Where(w => (w.Plats == "Ute" || w.Plats == "Balkong") && w.Temp.HasValue);

            var result = query
                .GroupBy(w => w.Datum.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    AvgTemp = g.Average(w => w.Temp.Value)
                })
                .OrderByDescending(x => x.AvgTemp)
                .Take(top)
                .ToList();

            Console.WriteLine($"\nVarmaste dagarna ({(indoor ? "Inne" : "Ute")}) - Top {top}:");
            int rank = 1;
            foreach (var day in result)
            {
                Console.WriteLine($"  {rank}. {day.Date:yyyy-MM-dd} - {day.AvgTemp:F1}°C");
                rank++;
            }
        }


        /// Sortera torraste till fuktigaste dagen

        public void ShowDriestDays(bool indoor, int top = 5)
        {
            var query = indoor ?
                _context.WeatherData.Where(w => (w.Plats == "Inne" || w.Plats == "Vardagsrum") && w.Luftfuktighet.HasValue) :
                _context.WeatherData.Where(w => (w.Plats == "Ute" || w.Plats == "Balkong") && w.Luftfuktighet.HasValue);

            var result = query
                .GroupBy(w => w.Datum.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    AvgHumidity = g.Average(w => (double)w.Luftfuktighet.Value) // Konvertera int till double
                })
                .OrderBy(x => x.AvgHumidity)
                .Take(top)
                .ToList();

            Console.WriteLine($"\nTorraste dagarna ({(indoor ? "Inne" : "Ute")}) - Top {top}:");
            int rank = 1;
            foreach (var day in result)
            {
                Console.WriteLine($"  {rank}. {day.Date:yyyy-MM-dd} - {day.AvgHumidity:F1}%");
                rank++;
            }
        }


        /// Beräknar och sorterar dagar efter mögelrisk
        /// 
        /// ALGORITM: Enkel mögelrisk-formel baserad på temperatur och luftfuktighet
        /// FORMEL: Om fukt > 75% då Risk = (fukt - 75) * (temp - 2) / 100, annars 0
        /// 
        /// MOTIVERING AV FORMEL:
        /// - Mögelväxt kräver hög luftfuktighet (>75% enligt SMHI)
        /// - Temperatur 5-30°C är optimal för mögel
        /// - Enkel linjär formel ger olika värden beroende på förhållanden
        /// - Projektbeskrivningen säger att exakt formel inte är kritisk
        /// 
        /// VAL AV IMPLEMENTATION:
        /// - Beräkning görs i SQL (snabbare än i C#-minnet)
        /// - Ternary operator för att sätta risk = 0 om fukt < 75%
        /// - Average() tar hänsyn till alla mätningar under dagen
        /// 
        /// DATASTRUKTUR: Anonymous type för att hålla flera beräknade värden

        public void ShowMoldRisk(bool indoor, int top = 5)
        {
            var query = indoor ?
                _context.WeatherData.Where(w => (w.Plats == "Inne" || w.Plats == "Vardagsrum") && w.Temp.HasValue && w.Luftfuktighet.HasValue) :
                _context.WeatherData.Where(w => (w.Plats == "Ute" || w.Plats == "Balkong") && w.Temp.HasValue && w.Luftfuktighet.HasValue);

            var result = query
                .GroupBy(w => w.Datum.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    AvgTemp = g.Average(w => w.Temp.Value),
                    AvgHumidity = g.Average(w => (double)w.Luftfuktighet.Value), // Konvertera
                    MoldRisk = g.Average(w => w.Luftfuktighet.Value > 75 ?
                        ((double)w.Luftfuktighet.Value - 75) * (w.Temp.Value - 2) / 100 : 0)
                })
                .OrderByDescending(x => x.MoldRisk)
                .Take(top)
                .ToList();

            Console.WriteLine($"\nHögst mögelrisk ({(indoor ? "Inne" : "Ute")}) - Top {top}:");
            int rank = 1;
            foreach (var day in result)
            {
                Console.WriteLine($"  {rank}. {day.Date:yyyy-MM-dd} - Risk: {day.MoldRisk:F2}, Temp: {day.AvgTemp:F1}°C, Fukt: {day.AvgHumidity:F1}%");
                rank++;
            }
        }


        /// Hittar datum för meteorologisk höst
        /// Definition enligt SMHI: 5 dygn i följd med medeltemperatur 0-10°C
        /// 
        /// ALGORITM: Sliding window över dagliga medeltemperaturer
        /// 
        /// STEG:
        /// 1. Gruppera alla mätningar per dag och beräkna medeltemperatur
        /// 2. Sortera dagarna i datumordning
        /// 3. Använd loop med Skip/Take för att skapa "fönster" om 5 dagar
        /// 4. Kontrollera om alla 5 dagar uppfyller kriteriet (0-10°C)
        /// 5. Returnera första träffen
        /// 
        /// VAL AV ALGORITM:
        /// - Sliding window är standard för "N i följd"-problem
        /// - Skip(i).Take(5) skapar varje 5-dagars fönster effektivt
        /// - All() metoden kontrollerar att ALLA dagar uppfyller villkoret
        /// 
        /// TIDSKOMPLEXITET: O(n*k) där n = antal dagar, k = fönsterstorlek (5)
        /// ALTERNATIV: Kunde användas mer avancerad algoritm, men data är liten (~60 dagar)
        /// 
        /// DATASTRUKTUR: List för att kunna använda Skip/Take och indexering

        public void ShowAutumnDate()
        {
            var dailyTemps = _context.WeatherData
                .Where(w => (w.Plats == "Ute" || w.Plats == "Balkong") && w.Temp.HasValue)
                .GroupBy(w => w.Datum.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    AvgTemp = g.Average(w => w.Temp.Value)
                })
                .OrderBy(x => x.Date)
                .ToList();

            for (int i = 0; i <= dailyTemps.Count - 5; i++)
            {
                var five = dailyTemps.Skip(i).Take(5).ToList();
                if (five.All(d => d.AvgTemp < 10 && d.AvgTemp > 0))
                {
                    Console.WriteLine($"\n Meteorologisk höst börjar: {five.First().Date:yyyy-MM-dd}");
                    Console.WriteLine($"   Temperaturer: {string.Join(", ", five.Select(d => $"{d.AvgTemp:F1}°C"))}");
                    return;
                }
            }

            Console.WriteLine("\n Ingen meteorologisk höst hittades i datasetet");
        }


        /// Meteorologisk vinter (5 dygn i följd under 0°C)

        public void ShowWinterDate()
        {
            var dailyTemps = _context.WeatherData
                .Where(w => (w.Plats == "Ute" || w.Plats == "Balkong") && w.Temp.HasValue)
                .GroupBy(w => w.Datum.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    AvgTemp = g.Average(w => w.Temp.Value)
                })
                .OrderBy(x => x.Date)
                .ToList();

            for (int i = 0; i <= dailyTemps.Count - 5; i++)
            {
                var five = dailyTemps.Skip(i).Take(5).ToList();
                if (five.All(d => d.AvgTemp < 0))
                {
                    Console.WriteLine($"\n Meteorologisk vinter börjar: {five.First().Date:yyyy-MM-dd}");
                    Console.WriteLine($"   Temperaturer: {string.Join(", ", five.Select(d => $"{d.AvgTemp:F1}°C"))}");
                    return;
                }
            }

            Console.WriteLine("\n Ingen meteorologisk vinter hittades (vintern 2016 var mild)");
        }
    }
}