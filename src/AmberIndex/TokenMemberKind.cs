namespace AmberIndex;

/// <summary>Why a member of a token or group is not part of the DTCG structure; see <see cref="TokenMember"/>.</summary>
public enum TokenMemberKind
{
    /// <summary>
    /// A <c>$</c>-prefixed member that is not a DTCG property for its position, such as <c>"$foo": 1</c>. Names
    /// beginning with <c>$</c> are reserved for the specification (spec 5.1.1), so it is never a token or group.
    /// </summary>
    UnknownProperty,

    /// <summary>
    /// A member without a <c>$</c> whose value is not an object, such as <c>"comment": "tuned for the boss fight"</c>.
    /// The DTCG places notes in <c>$description</c> and tool data in <c>$extensions</c>.
    /// </summary>
    Note,
}
