using BudsTray.Core.Auth;

namespace BudsTray.Tests;

public class SaferPlusTests
{
    // Vectors from MiBudsClient tests/test_command_auth.py (validated against real Redmi Buds).
    [Theory]
    [InlineData("9762e8a1836d32cc4b7b8605c553545f", "f7fe2d0211bab715efe4c33ac740574d")]
    [InlineData("9ddc4d55a9f74b1c2df9d11a2762b281", "ac0512878403a24c87d1b6cb974061c9")]
    [InlineData("a979ae189a0c36bf973de72297ed1595", "7b09a3799fa3005472c2673c9c45e82b")]
    [InlineData("57990d37d3dad961ee7e6a092ba4f2ef", "6b21b2bdd693d3147ee9e6f41e46eb87")]
    [InlineData("60c881a805416aeeaa3a1e079d879568", "787748b987ecf34ab33464eaa78f44ba")]
    public void ChallengeResponse_MatchesVectors(string challenge, string answer) =>
        Assert.Equal(Hex.Parse(answer), SaferPlus.ChallengeResponse(Hex.Parse(challenge)));

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(17)]
    public void ChallengeResponse_RejectsWrongLength(int length) =>
        Assert.Throws<ArgumentException>(() => SaferPlus.ChallengeResponse(new byte[length]));
}
