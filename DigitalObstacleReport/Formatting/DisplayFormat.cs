using System.Globalization;
using System.Text.Json;

namespace DigitalObstacleReport.Formatting
{
    /// <summary>
    /// Felles visningsformat for datoer og lokasjoner, slik at alle sider viser dem likt.
    /// Formatene bruker invariant kultur, så månedsnavn er de samme uansett serverens språkinnstilling
    /// (søket i rapportlistene matcher mot den samme teksten).
    /// </summary>
    public static class DisplayFormat
    {
        /// <summary>Dato i lister, f.eks. "Dec 04, 2026". Månedsnavn unngår forvekslingen 12/04 vs. 04/12.</summary>
        public const string DateFormat = "MMM dd, yyyy";

        /// <summary>Dato med klokkeslett, f.eks. "Dec 04, 2026 17:30".</summary>
        public const string DateTimeFormat = "MMM dd, yyyy HH:mm";

        public static string Date(DateTime value) =>
            value.ToString(DateFormat, CultureInfo.InvariantCulture);

        public static string DateAndTime(DateTime value) =>
            value.ToString(DateTimeFormat, CultureInfo.InvariantCulture);

        /// <summary>
        /// Kort beskrivelse av en GeoJSON-lokasjon for tabeller: "Lat: 58.1467, Lng: 7.9956" for punkt,
        /// "Line, 3 points from Lat: …, Lng: …" for linje, og "-" når lokasjonen mangler eller ikke kan leses.
        /// </summary>
        public static string Location(string? geoJson)
        {
            if (string.IsNullOrWhiteSpace(geoJson))
            {
                return "-";
            }

            try
            {
                using var document = JsonDocument.Parse(geoJson);
                var root = document.RootElement;
                var type = root.GetProperty("type").GetString();
                var coordinates = root.GetProperty("coordinates");

                if (type == "Point")
                {
                    return Coordinate(coordinates);
                }

                if (type == "LineString" && coordinates.GetArrayLength() > 0)
                {
                    var count = coordinates.GetArrayLength();
                    return $"Line, {count} points from {Coordinate(coordinates[0])}";
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException)
            {
                // Ugyldig eller uventet format vises som manglende lokasjon
            }

            return "-";
        }

        // GeoJSON lagrer [lengdegrad, breddegrad]; fire desimaler er omtrent 10 meters presisjon.
        private static string Coordinate(JsonElement lngLat) =>
            string.Create(CultureInfo.InvariantCulture,
                $"Lat: {lngLat[1].GetDouble():0.0000}, Lng: {lngLat[0].GetDouble():0.0000}");
    }
}
