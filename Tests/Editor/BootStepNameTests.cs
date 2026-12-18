using NUnit.Framework;
using RiseOn.Bootstrap.Editor;

namespace RiseOn.Bootstrap.Tests {
    public class BootStepNameTests {
        [Test] public void ReservedKeywordsCannotBecomeTemplateClassNames() {
            foreach (var keyword in "abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while".Split(' ')) Assert.That(BootSettingsAuthoring.IsValidStepName(keyword), Is.False, keyword);
        }
        [Test] public void CompilerTokensAndGeneratedDeclarationCollisionsAreRejected() {
            foreach (var name in new[] { "__arglist", "__makeref", "__reftype", "__refvalue", "CreateDefaults", "Declare", "ExecuteAsync", "System", "RiseOn", "UnityEngine", "UnityEditor" }) Assert.That(BootSettingsAuthoring.IsValidStepName(name), Is.False, name);
        }
        [Test] public void QualifiedTypeAndMemberNamesRemainValid() {
            foreach (var name in new[] { "BootStep", "BootStepSettings", "BootDeclaration", "BootResult", "BootContext", "Task", "CancellationToken", "ScriptableObject", "Resources", "CreateAssetMenu", "Boot", "Current", "current", "Initialize", "Stages", "Begin", "settings", "context", "token", "ToString", "Name", "Owner" }) Assert.That(BootSettingsAuthoring.IsValidStepName(name), Is.True, name);
        }
        [Test] public void OrdinaryAndContextualNamesRemainValid() {
            foreach (var name in new[] { "StartupStep", "_Startup2", "Class", "record", "await", "var", "global" }) Assert.That(BootSettingsAuthoring.IsValidStepName(name), Is.True, name);
            foreach (var name in new[] { null, "", "9Bad", "Bad-Name", "@class", "two words", "A.B", "A\n", "A\r", "A\r\n", "A ", " A", "A\t" }) Assert.That(BootSettingsAuthoring.IsValidStepName(name), Is.False, name);
        }
    }
}