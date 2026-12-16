namespace BudsTray.Tests;

/// <summary>Frames captured from the owner's REDMI Buds 6 Pro (PID 509D, fw 1.1.9.9) on 2026-12-16.</summary>
public static class Golden
{
    public const string IdentityRequest = "fe dc ba c4 02 00 05 31 ff ff ff ff ef";
    public const string IdentityReply =
        "FE DC BA 04 02 00 3E 00 31 11 00 52 45 44 4D 49 20 42 75 64 73 20 36 20 50 72 6F 05 01 11 99 11 99 02 02 5A 05 03 " +
        "27 17 50 9D 02 04 01 02 05 00 03 06 11 99 02 08 01 04 07 5A 5A FF 02 0D 01 02 0E 03 02 0F 01 EF";

    public const string Read04 = "fe dc ba c4 f3 00 03 32 00 04 ef";
    public const string Read04Reply = "FE DC BA 04 F3 00 06 00 32 03 00 04 01 EF";
    public const string Read06 = "fe dc ba c4 f3 00 03 33 00 06 ef";
    public const string Read06Reply = "FE DC BA 04 F3 00 07 00 33 04 00 06 00 00 EF";
    public const string Read07 = "fe dc ba c4 f3 00 03 34 00 07 ef";
    public const string Read07Reply = "FE DC BA 04 F3 00 06 00 34 03 00 07 00 EF";
    public const string Read2F = "fe dc ba c4 f3 00 03 35 00 2f ef";
    public const string Read2FReply = "FE DC BA 04 F3 00 06 00 35 03 00 2F 00 EF";
    public const string Write2FOn = "fe dc ba c4 f2 00 05 36 03 00 2f 01 ef";
    public const string Write2FAck = "FE DC BA 04 F2 00 02 00 36 EF";
    public const string ReadBack2F = "fe dc ba c4 f3 00 03 37 00 2f ef";
    public const string NoticeF4 = "FE DC BA 87 F4 00 05 02 03 00 0C 00 EF";
    public const string ReadBack2FReply = "FE DC BA 04 F3 00 06 00 37 03 00 2F 01 EF";
    public const string Write2FOff = "fe dc ba c4 f2 00 05 38 03 00 2f 00 ef";
    public const string Write2FOffAck = "FE DC BA 04 F2 00 02 00 38 EF";
}
