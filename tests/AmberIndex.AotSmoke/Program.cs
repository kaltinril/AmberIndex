using System;
using System.Globalization;
using AmberIndex;

// TODO(T01.7.2): extend to the specified smoke run (resolve, edit and save a fixture) once those APIs exist.
var valid = TokenDocument.Load("{\"Enemy\": {\"Speed\": {\"$value\": 120, \"$type\": \"number\"}}}");
if (valid.Errors.Count != 0)
{
    Console.Error.WriteLine("AOT smoke FAILED: the valid document reported " + valid.Errors.Count.ToString(CultureInfo.InvariantCulture) + " error(s).");
    return 1;
}

var truncated = TokenDocument.Load("{\"Enemy\": ");
if (truncated.Errors.Count != 1 || truncated.Errors[0].Kind != TokenErrorKind.MalformedJson)
{
    Console.Error.WriteLine("AOT smoke FAILED: the truncated document did not report exactly one MalformedJson error.");
    return 1;
}

var error = truncated.Errors[0];
Console.WriteLine(
    "AOT smoke OK: valid document has 0 errors; truncated document has MalformedJson at line "
    + error.Line.ToString(CultureInfo.InvariantCulture) + ", column " + error.Column.ToString(CultureInfo.InvariantCulture) + ".");
return 0;
