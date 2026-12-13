using System.Runtime.CompilerServices;

// Allow the trusted test assembly to exercise detached runtime contracts
// without making capital-loss authority a public gameplay API.
[assembly: InternalsVisibleTo("GlobalArena.Tests")]
