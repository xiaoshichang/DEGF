using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        public GameObject Root { get; private set; }
        public GameObject EntityRoot { get; private set; }

        private void _InitializeRoot()
        {
            if (Root != null)
            {
                return;
            }
            Root = new GameObject("GameInstance");
            UnityEngine.Object.DontDestroyOnLoad(Root);
            EntityRoot = new GameObject("EntityRoot");
            EntityRoot.transform.SetParent(Root.transform, false);
        }

        private void _UninitRoot()
        {
            var root = Root;
            Root = null;
            EntityRoot = null;
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
        }
    }
}
