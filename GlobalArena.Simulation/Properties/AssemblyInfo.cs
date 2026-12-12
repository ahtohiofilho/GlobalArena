using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("GlobalArena.Tests")]
// Trusted experimental client composition root; UI consumes only Player snapshots.
[assembly: InternalsVisibleTo("GlobalArena.Godot")]
