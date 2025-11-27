using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TempFuktAnalys.Models
{
    
    /// Representerar en mätning från befintlig databas

    [Table("TempFuktData")] // tabellnamn
    public class WeatherData
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [Column("Datum")] 
        public DateTime Datum { get; set; }

        [Required]
        [MaxLength(50)]
        [Column("Plats")] 
        public string Plats { get; set; }

        [Column("Temp")] // (float i DB)
        public double? Temp { get; set; }

        [Column("Luftfuktighet")] // (int i DB)
        public int? Luftfuktighet { get; set; }

        // Hjälpmetoder
        public bool IsIndoor() => Plats == "Inne" || Plats == "Vardagsrum";
        public bool IsOutdoor() => Plats == "Ute" || Plats == "Balkong";

        // Extrahera datum utan tid
        public DateTime Date => Datum.Date;
    }
}