using System.Globalization;
using DigitalObstacleReport.Formatting;
using Xunit;

namespace DigitalObstacleReport.Tests
{
    public class DisplayFormatTests
    {
        // Hva: sikrer at lokasjonsoppsummeringen i rapportlistene håndterer både punkt og linje.
        // Hvorfor: listene viste tidligere "-" for alle linjehinder (f.eks. kraftlinjer).
        [Theory]
        [InlineData("{\"type\":\"Point\",\"coordinates\":[7.9956,58.1467]}", "Lat: 58.1467, Lng: 7.9956")]
        [InlineData("{\"type\":\"Point\",\"coordinates\":[8,58.1]}", "Lat: 58.1000, Lng: 8.0000")]
        [InlineData("{\"type\":\"LineString\",\"coordinates\":[[8.0012,58.1501],[8.025,58.162],[8.03,58.17]]}", "Line, 3 points from Lat: 58.1501, Lng: 8.0012")]
        [InlineData(null, "-")]
        [InlineData("", "-")]
        [InlineData("not json", "-")]
        [InlineData("{\"type\":\"Point\"}", "-")]
        [InlineData("{\"type\":\"Polygon\",\"coordinates\":[]}", "-")]
        [InlineData("{\"type\":\"LineString\",\"coordinates\":[]}", "-")]
        public void Location_SummarisesPointsAndLines(string? geoJson, string expected)
        {
            Assert.Equal(expected, DisplayFormat.Location(geoJson));
        }

        // Hva: sikrer at datoer vises likt uansett serverens kultur (f.eks. norsk).
        // Hvorfor: søket i rapportlistene matcher mot den viste datoen, og "12/04" er tvetydig for norske brukere.
        [Fact]
        public void Dates_UseInvariantMonthNames()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("nb-NO");
                var value = new DateTime(2026, 12, 4, 17, 30, 0);

                Assert.Equal("Dec 04, 2026", DisplayFormat.Date(value));
                Assert.Equal("Dec 04, 2026 17:30", DisplayFormat.DateAndTime(value));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }
}
