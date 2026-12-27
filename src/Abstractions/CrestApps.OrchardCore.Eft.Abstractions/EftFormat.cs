namespace CrestApps.OrchardCore.Eft;

/// <summary>
/// The sizes of a Payments Canada Standard 005 file.
/// </summary>
public static class EftFormat
{
    /// <summary>
    /// The characters in every record.
    /// </summary>
    public const int RecordLength = 1464;

    /// <summary>
    /// The characters of one payment in a record.
    /// </summary>
    public const int SegmentLength = 240;

    /// <summary>
    /// The most payments one record holds.
    /// </summary>
    public const int SegmentsPerRecord = 6;

    /// <summary>
    /// The digits of an institution number: a zero, the institution (3) and the branch transit (5).
    /// </summary>
    public const int InstitutionNumberLength = 9;

    /// <summary>
    /// The most characters of an account number.
    /// </summary>
    public const int AccountNumberLength = 12;

    /// <summary>
    /// The most characters of the originator's id.
    /// </summary>
    public const int OriginatorIdLength = 10;

    /// <summary>
    /// The digits of the data centre that receives the file.
    /// </summary>
    public const int DataCentreLength = 5;

    /// <summary>
    /// The most characters of the originator's short name.
    /// </summary>
    public const int ShortNameLength = 15;

    /// <summary>
    /// The most characters of the originator's long name, and of a payee's name.
    /// </summary>
    public const int LongNameLength = 30;

    /// <summary>
    /// The most characters of the originator's user id at the direct clearer.
    /// </summary>
    public const int DirectClearerUserIdLength = 10;

    /// <summary>
    /// The most characters of the originator's reference of one payment.
    /// </summary>
    public const int CrossReferenceLength = 19;

    /// <summary>
    /// The most characters of the free text of one payment.
    /// </summary>
    public const int SundryLength = 15;

    /// <summary>
    /// The highest file creation number. The one after it is 1.
    /// </summary>
    public const int MaxFileCreationNumber = 9999;

    /// <summary>
    /// The largest amount of one payment: ten digits, in cents.
    /// </summary>
    public const decimal MaxAmount = 99_999_999.99m;
}
