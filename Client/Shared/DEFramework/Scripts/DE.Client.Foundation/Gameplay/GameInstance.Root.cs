using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        /// <summary>本玩法世界的持久化根节点，系统和实体全部清理后才销毁。</summary>
        public GameObject Root { get; private set; }
        /// <summary>全部实体 Root 的平铺容器；空间成员关系不改变实体的父节点。</summary>
        public GameObject EntityRoot { get; private set; }

        /// <summary>由实例初始化创建根节点及实体容器，初始化顺序由 Application 保证。</summary>
        private void _InitializeRoot()
        {
            Root = new GameObject("GameInstance");
            UnityEngine.Object.DontDestroyOnLoad(Root);
            EntityRoot = new GameObject("EntityRoot");
            EntityRoot.transform.SetParent(Root.transform, false);
        }

        /// <summary>撤销根节点引用并销毁实际持有的节点，允许部分初始化或 Unity 已先销毁节点。</summary>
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
