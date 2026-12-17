using UnifiedPOS.Domain.Loyalty;
namespace UnifiedPOS.Tests.Loyalty;

public class MemberCodeTests
{
    [Fact]
    public void BR_R04_member_code_is_TS_dash_8_characters_without_look_alikes()
    {
        var codes = Enumerable.Range(0, 500).Select(_ => MemberCode.Generate()).ToList();

        codes.Should().OnlyContain(c => c.Length == 11 && c.StartsWith("TS-") && MemberCode.IsValid(c));
        codes.SelectMany(c => c[3..]).Should().NotContain(['0', 'O', '1', 'I']);
        codes.Distinct().Should().HaveCount(codes.Count);
    }

    [Fact]
    public void BR_R04_generation_uses_the_whole_alphabet()
    {
        var position = 0;

        var code = MemberCode.Generate(bound => position++ * 31 % bound);

        code.Should().Be("TS-2ZYXWVUT");
    }

    [Theory]
    [InlineData("TS-7K4M9QXP", true)]
    [InlineData("TS-7K4M9QX", false)]
    [InlineData("TS-7K4M9QX0", false)]
    [InlineData("TS-7K4M9QXO", false)]
    [InlineData("ts-7K4M9QXP", false)]
    [InlineData("XX-7K4M9QXP", false)]
    [InlineData(null, false)]
    public void BR_R04_validation(string? code, bool valid)
    {
        MemberCode.IsValid(code).Should().Be(valid);
    }

    [Fact]
    public void Typed_or_scanned_codes_are_normalized()
    {
        MemberCode.Normalize("  ts-7k4m9qxp ").Should().Be("TS-7K4M9QXP");
        MemberCode.Normalize("TS-0000").Should().BeNull();
        MemberCode.Normalize(null).Should().BeNull();
    }
}
