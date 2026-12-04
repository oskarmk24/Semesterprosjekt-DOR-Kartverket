using System.ComponentModel.DataAnnotations;
using DigitalObstacleReport.Models;
using Xunit;

namespace DigitalObstacleReport.Tests
{
    public class ObstacleDataValidationTests
    {
        // Hva: sikrer at kun kategoriene fra skjemaet (eller ingen type) godtas.
        // Hvorfor: typen vises i kartets popup for alle brukere. Tidligere ble fritekst fra en manipulert
        //          forespørsel lagret, og HTML i den ble vist som klikkbare lenker i kartet.
        [Theory]
        [InlineData(ObstacleData.Categories.Point, true)]
        [InlineData(ObstacleData.Categories.Line, true)]
        [InlineData(ObstacleData.Categories.Area, true)]
        [InlineData(ObstacleData.Categories.Other, true)]
        [InlineData(null, true)]
        [InlineData("Crane", false)]
        [InlineData("punkt", false)]
        [InlineData("<a href=\"https://example.invalid\">Log in again</a>", false)]
        public void ObstacleType_OnlyFormCategoriesAreValid(string? type, bool expectedValid)
        {
            var data = new ObstacleData
            {
                ObstacleType = type,
                ObstacleLocation = "{\"type\":\"Point\",\"coordinates\":[8.0,58.1]}"
            };

            var results = new List<ValidationResult>();
            var isValid = Validator.TryValidateObject(data, new ValidationContext(data), results, validateAllProperties: true);

            Assert.Equal(expectedValid, isValid);
            if (!expectedValid)
            {
                Assert.Contains(results, r => r.MemberNames.Contains(nameof(ObstacleData.ObstacleType)));
            }
        }
    }
}
