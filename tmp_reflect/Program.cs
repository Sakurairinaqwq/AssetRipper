using System;
using System.Reflection;
using ICSharpCode.Decompiler.CSharp.ProjectDecompiler;
class Program { static void Main() { foreach(var m in typeof(WholeProjectDecompiler).GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly)) if(m.Name.Contains("ProjectFile")||m.Name.Contains("DecompileProject")) Console.WriteLine(m); } }
