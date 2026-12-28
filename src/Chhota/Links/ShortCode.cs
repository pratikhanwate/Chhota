namespace Chhota.Links;

/// <summary>Turns a sequential id into a fixed-length, non-sequential Base62 code.</summary>
public static class ShortCode
{
    public const int Length = 7;
    public const long Capacity = 3_521_614_606_208; // 62^7

    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    // Shares no factor with 62 (2 x 31), so multiplying modulo 62^7 is a
    // one-to-one mapping: different ids always give different codes.
    // It is close to 62^7 divided by the golden ratio, which spreads neighbours far apart.
    private const long Multiplier = 2_176_477_521_957;

    public static string FromId(long id)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(id, Capacity);

        // UInt128 because the product overflows 64 bits for large ids.
        var n = (long)((UInt128)id * (UInt128)Multiplier % (UInt128)Capacity);

        Span<char> code = stackalloc char[Length];
        for (var i = Length - 1; i >= 0; i--)
        {
            code[i] = Alphabet[(int)(n % 62)];
            n /= 62;
        }
        return new string(code);
    }
}
