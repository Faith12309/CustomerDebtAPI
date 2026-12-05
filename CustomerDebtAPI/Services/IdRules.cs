using System.Text.RegularExpressions;

namespace CustomerDebtAPI.Services
{
    // Format rules for the ID numbers. The same rules are on the frontend
    // (src/utils/idFormats.js) so the form can warn before saving.
    public static class IdRules
    {
        private sealed record Rule(Regex Pattern, string Message);

        private static readonly Rule Other = new Rule(
            new Regex(@"^[A-Z0-9/]{5,30}$"),
            "ID number must be 5 to 30 letters or digits.");

        private static readonly Dictionary<string, Rule> Rules =
            new Dictionary<string, Rule>(StringComparer.OrdinalIgnoreCase)
            {
                ["PhilSys National ID"] = new Rule(new Regex(@"^\d{16}$"),
                    "PhilSys ID number must be 16 digits."),
                ["Driver's License"] = new Rule(new Regex(@"^[A-Z]\d{10}$"),
                    "Driver's License number must look like N01-12-123456 (1 letter and 10 digits)."),
                ["Passport"] = new Rule(new Regex(@"^([A-Z]\d{7}[A-Z]|[A-Z]{2}\d{7})$"),
                    "Passport number must look like P1234567A (letter, 7 digits, letter)."),
                ["UMID"] = new Rule(new Regex(@"^\d{12}$"),
                    "UMID number (CRN) must be 12 digits."),
                ["SSS ID"] = new Rule(new Regex(@"^\d{10}$"),
                    "SSS number must be 10 digits."),
                ["PhilHealth ID"] = new Rule(new Regex(@"^\d{12}$"),
                    "PhilHealth number must be 12 digits."),
                ["TIN ID"] = new Rule(new Regex(@"^\d{9}(\d{3})?$"),
                    "TIN must be 9 or 12 digits."),
                ["Postal ID"] = Other,
                ["Voter's ID"] = Other,
                ["Senior Citizen ID"] = Other,
                ["PWD ID"] = Other,
                ["Student ID"] = Other,
                ["Other valid ID"] = Other
            };

        // "n01-12 123456" -> "N0112123456" (used to check the format and to find duplicates)
        public static string Normalize(string? idNumber) =>
            Regex.Replace((idNumber ?? string.Empty).Trim().ToUpperInvariant(), @"[\s\-]", "");

        // Returns an error message, or null when the ID type and number are fine
        public static string? Validate(string? idType, string? idNumber)
        {
            if (string.IsNullOrWhiteSpace(idType) || !Rules.TryGetValue(idType.Trim(), out var rule))
                return "Please choose a valid ID type.";

            return rule.Pattern.IsMatch(Normalize(idNumber)) ? null : rule.Message;
        }
    }
}
