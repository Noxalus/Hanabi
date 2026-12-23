using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hanabi.Unity.Editor
{
    internal static class HanabiMenu
    {
        private const string NewScript = "Packages/com.noxalus.hanabi/Editor/New Pattern.hanabi.txt";

        [MenuItem("Assets/Create/Hanabi/Script", false, 80)]
        private static void CreateScript() =>
            ProjectWindowUtil.CreateScriptAssetFromTemplateFile(Path.GetFullPath(NewScript), "New Pattern.hanabi");

        [MenuItem("GameObject/Hanabi/Bullet Field", false, 10)]
        private static void CreateField(MenuCommand command) => Create<HanabiField>("Bullet Field", command);

        [MenuItem("GameObject/Hanabi/Emitter", false, 11)]
        private static void CreateEmitter(MenuCommand command) => Create<HanabiEmitter>("Emitter", command);

        private static void Create<T>(string name, MenuCommand command) where T : Component
        {
            var created = new GameObject(name, typeof(T));
            GameObjectUtility.SetParentAndAlign(created, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(created, $"Create {name}");
            Selection.activeObject = created;
        }
    }
}
