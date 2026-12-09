using UnityEditor;

namespace MujocoQuest.EditorTools
{
    static class AssetFolders
    {
        /// <summary>Creates a project folder such as "Assets/XR/Settings" and any missing parents.</summary>
        public static void Ensure(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            var slash = folder.LastIndexOf('/');
            var parent = folder.Substring(0, slash);
            Ensure(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1));
        }
    }
}
