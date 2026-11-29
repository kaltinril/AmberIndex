using System;
using AmberIndex;

// TODO(T01.7.2): replace with the specified smoke run (load, resolve, edit and save a fixture) once
// those APIs exist; until then it only proves the core links into a Native AOT binary and runs.
var packageId = AmberIndexInfo.PackageId;
if (packageId != "AmberIndex")
{
    Console.Error.WriteLine($"AOT smoke FAILED: expected package ID 'AmberIndex' but was '{packageId}'.");
    return 1;
}

Console.WriteLine("AOT smoke OK");
return 0;
