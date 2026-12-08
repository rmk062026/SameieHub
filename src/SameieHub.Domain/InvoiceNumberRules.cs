namespace SameieHub.Domain;

/// <summary>The limits of the numbers on an invoice. A number with too many decimals is refused, never rounded.</summary>
internal static class InvoiceNumberRules
{
    public const int MoneyDecimals = 2;
    public const decimal MaxMoney = 999_999_999.99m;

    public const int QuantityDecimals = 6;
    public const decimal MaxQuantity = 9_999_999.999999m;
    public const decimal MaxUnitPrice = 999_999.999999m;

    /// <exception cref="ArgumentException">The amount has more than two decimals or is too large (ParamName <paramref name="field"/>).</exception>
    public static decimal EnsureMoney(decimal value, string field)
    {
        return Ensure(value, MoneyDecimals, MaxMoney, field);
    }

    public static decimal? EnsureMoney(decimal? value, string field)
    {
        return value == null ? null : EnsureMoney(value.Value, field);
    }

    /// <exception cref="ArgumentException">The number has more than six decimals or is too large (ParamName <paramref name="field"/>).</exception>
    public static decimal? EnsureQuantity(decimal? value, string field)
    {
        return value == null ? null : Ensure(value.Value, QuantityDecimals, MaxQuantity, field);
    }

    public static decimal? EnsureUnitPrice(decimal? value, string field)
    {
        return value == null ? null : Ensure(value.Value, QuantityDecimals, MaxUnitPrice, field);
    }

    private static decimal Ensure(decimal value, int decimals, decimal max, string field)
    {
        if (Math.Abs(value) > max || decimal.Round(value, decimals) != value)
        {
            throw new ArgumentException($"{field} must be at most {max} and have at most {decimals} decimals.", field);
        }

        return value;
    }
}
