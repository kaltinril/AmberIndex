namespace AmberIndex.Reading;

/// <summary>What a member of a group, token or reference object is (object model section 1).</summary>
internal enum MemberRole
{
    /// <summary><c>$value</c> (spec 5.1).</summary>
    Value,

    /// <summary><c>$type</c> (spec 5.2.2).</summary>
    Type,

    /// <summary><c>$description</c> (spec 5.2.1).</summary>
    Description,

    /// <summary><c>$deprecated</c> (spec 5.2.4).</summary>
    Deprecated,

    /// <summary><c>$extensions</c> (spec 5.2.3).</summary>
    Extensions,

    /// <summary><c>$extends</c> in a group (spec 6.4).</summary>
    Extends,

    /// <summary><c>$ref</c> in a token or reference object (spec 7.1.2; conformance matrix A07).</summary>
    Ref,

    /// <summary>A non-<c>$</c> name whose value is an object without <c>$value</c> or <c>$ref</c> (spec 6.1).</summary>
    ChildGroup,

    /// <summary>A non-<c>$</c> name whose value is an object with <c>$value</c> (spec 5.1).</summary>
    ChildToken,

    /// <summary>A non-<c>$</c> name whose value is a reference object (conformance matrix A07).</summary>
    ChildRefObject,

    /// <summary><c>$root</c> in a group (spec 6.2).</summary>
    RootToken,

    /// <summary>
    /// Any other <c>$</c> key, kept raw (spec 5.1.1; conformance matrix A09). The document root's <c>$schema</c>
    /// has this role too, but is not reported.
    /// </summary>
    UnknownProperty,

    /// <summary>A non-<c>$</c> name whose value is not an object (D-03), kept raw.</summary>
    NoteMember,
}
