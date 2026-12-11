using System.Linq;
using MujocoQuest.QuestInput;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Compilation;

namespace MujocoQuest.Tests
{
    public sealed class QuestInputBuildTests
    {
        [Test]
        public void InputAssemblyIsEditorOnlyAndExcludedFromPlayerCompilation()
        {
            string inputAssembly = typeof(LocalQuestInput).Assembly.GetName().Name;
            var editor = CompilationPipeline.GetAssemblies(AssembliesType.Editor).Single(a => a.name == inputAssembly);
            Assert.That(editor.flags.HasFlag(AssemblyFlags.EditorAssembly), Is.True);
            Assert.That(CompilationPipeline.GetAssemblies(AssembliesType.Player).Select(a => a.name), Does.Not.Contain(inputAssembly),
                $"Active build target: {EditorUserBuildSettings.activeBuildTarget}");
        }
    }
}
