// WPF projects drop System.IO from implicit usings because System.Windows.Shapes.Path clashes with System.IO.Path.
// No code file here imports System.Windows.Shapes, so it is safe to bring System.IO back globally.
global using System.IO;
