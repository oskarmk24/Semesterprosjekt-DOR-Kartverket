namespace DigitalObstacleReport.Models
{
    /// <summary>
    /// Gyldige verdier for <see cref="Report.Status"/>.
    /// Lagres som tekst i databasen, så verdiene må ikke endres uten en datamigrering.
    /// </summary>
    public static class ReportStatus
    {
        /// <summary>Utkast som piloten har lagret, men ikke sendt inn.</summary>
        public const string Draft = "Draft";

        /// <summary>Innsendt og venter på behandling av en registerfører.</summary>
        public const string Pending = "Pending";

        /// <summary>Godkjent av en registerfører; vises på kartet over hinder.</summary>
        public const string Approved = "Approved";

        /// <summary>Avslått av en registerfører, med begrunnelse.</summary>
        public const string Rejected = "Rejected";
    }
}
