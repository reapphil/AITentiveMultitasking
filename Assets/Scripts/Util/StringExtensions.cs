using System;
using System.Linq;

public static class StringExtensions
{
    public static string FirstCharToUpper(this string input) =>
        input switch
        {
            null => throw new ArgumentNullException(nameof(input)),
            "" => throw new ArgumentException($"{nameof(input)} cannot be empty", nameof(input)),
            _ => input[0].ToString().ToUpper() + input.Substring(1)
        };

    public static string FirstCharToLower(this string input) =>
    input switch
    {
        null => throw new ArgumentNullException(nameof(input)),
        "" => throw new ArgumentException($"{nameof(input)} cannot be empty", nameof(input)),
        _ => input[0].ToString().ToLower() + input.Substring(1)
    };

    public static bool TryParseEnum<TEnum>(this string? value, out TEnum result, bool ignoreCase = true) where TEnum : struct, Enum
    {
        result = default;

        if (string.IsNullOrWhiteSpace(value))
            return false;

        // Preserve normal Enum.TryParse behavior.
        if (Enum.TryParse(value, ignoreCase, out result))
            return true;

        string normalizedInput = Normalize(value);

        foreach (string enumName in Enum.GetNames(typeof(TEnum)))
        {
            string normalizedEnumName = Normalize(enumName);

            if (string.Equals(
                    normalizedInput,
                    normalizedEnumName,
                    ignoreCase
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal))
            {
                return Enum.TryParse(enumName, out result);
            }
        }

        return false;
    }

    private static string Normalize(string value)
    {
        return new string(value
            .Where(char.IsLetterOrDigit)
            .ToArray());
    }
}