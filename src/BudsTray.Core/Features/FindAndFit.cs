namespace BudsTray.Core.Features;

/// <summary>Which bud Find my buds rings. Wire values from the phone capture.</summary>
public enum BudSide : byte { Left = 1, Right = 2, Both = 3 }

/// <summary>Find my buds as the buds echo it: whether it is ringing, and which side.</summary>
public sealed record FindState(bool On, BudSide Side)
{
    public static FindState Parse(byte[] v)
    {
        if (v.Length != 2 || v[1] is < 1 or > 3) throw new FormatException("Find my buds is [on, side 1..3]");
        return new FindState(v[0] != 0, (BudSide)v[1]);
    }
}

public enum FitStatus { NotTested, Testing, Good, CheckFit }

/// <summary>Fit-test result per bud: 00 not tested, 03 testing, 01 good; anything else means the fit needs checking.</summary>
public sealed record FitResult(FitStatus Left, FitStatus Right)
{
    public static FitResult Parse(byte[] v)
    {
        if (v.Length != 2) throw new FormatException("Fit result is [left, right]");
        return new FitResult(Status(v[0]), Status(v[1]));
    }

    private static FitStatus Status(byte b) => b switch
    {
        0x00 => FitStatus.NotTested,
        0x01 => FitStatus.Good,
        0x03 => FitStatus.Testing,
        _ => FitStatus.CheckFit,
    };
}
