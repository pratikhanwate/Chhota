using Chhota.Links;

namespace Chhota.Tests;

public class ShortCodeTests
{
    [Fact]
    public void Codes_are_unique_and_seven_characters()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        for (long id = 0; id < 200_000; id++)
        {
            var code = ShortCode.FromId(id);
            Assert.Equal(ShortCode.Length, code.Length);
            Assert.True(codes.Add(code), $"Duplicate code {code} at id {id}");
        }
    }

    [Fact]
    public void Neighbouring_ids_give_unrelated_codes()
    {
        Assert.NotEqual(ShortCode.FromId(1)[..3], ShortCode.FromId(2)[..3]);
    }

    [Fact]
    public void Largest_id_works_and_the_next_is_rejected()
    {
        Assert.Equal(ShortCode.Length, ShortCode.FromId(ShortCode.Capacity - 1).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => { ShortCode.FromId(ShortCode.Capacity); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { ShortCode.FromId(-1); });
    }
}
