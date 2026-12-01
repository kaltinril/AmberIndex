// Type determination: a token's own $type, else its nearest group's, and the findings for a missing or unknown type.
using AmberIndex.Internal;
using AmberIndex.Reading;

namespace AmberIndex.Resolving;

internal static partial class TokenResolver
{
    private sealed partial class Walker
    {
        // The token's own $type; one that is not a string is reported where it is written (InvalidPropertyValue, at load)
        // and leaves the token untyped and broken.
        private void SetOwnType(ResolvedToken token)
        {
            if (token.Node.TypeMember is not { } own)
            {
                return;
            }

            if (own.Text is null)
            {
                Break(token, token);
                return;
            }

            token.Type = own.Text;
            token.TypeMember = own;
            token.TypeSource = TypeSource.Explicit;
            ReportUnknownType(token, own, token.Layer);
        }

        private void SetGroupType(ResolvedToken token, bool reportMissing)
        {
            var key = token.Node.Holder!.KeySpan.Start;
            if (token.NearestGroupType() is not { } found)
            {
                Break(token, token);
                if (reportMissing)
                {
                    Report(TokenErrorKind.MissingType, key, token, NoType);
                }

                return;
            }

            var (member, group) = (found.Member, found.Node);
            if (member.Text is null)
            {
                Break(token, token);
                if (reportMissing)
                {
                    if (!groupTypeMessages.TryGetValue(group, out var message))
                    {
                        message = $"The nearest $type above this token, on {GroupName(group)}, is not a string, so the token has no type (spec 5.2.2).";
                        groupTypeMessages[group] = message;
                    }

                    Report(TokenErrorKind.MissingType, key, token, message);
                }

                return;
            }

            token.Type = member.Text;
            token.TypeMember = member;
            token.TypeSource = TypeSource.Group;
            ReportUnknownType(token, member, found.Layer);
        }

        // Conformance matrix A29: reported for each token whose own or inherited $type names it, never for a reference that
        // takes its target's type, which is reported at the target.
        private void ReportUnknownType(ResolvedToken token, Member type, int layer)
        {
            if (!TypeDetermination.IsDefined(type.Text!))
            {
                Report(TokenErrorKind.UnknownType, layer, type.ValueSpan.Start, token, UnknownTypeMessage);
            }
        }

        private static string GroupName(ObjectNode group) =>
            group.Path.Length == 0 ? "the document's root group" : $"the group '{Excerpt.Of(group.Path)}'";
    }
}
