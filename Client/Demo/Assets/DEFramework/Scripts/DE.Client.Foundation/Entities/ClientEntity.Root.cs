using System;
using UnityEngine;

namespace DE.Client.Entities
{
    public abstract partial class ClientEntity
    {
        public GameObject Root { get; private set; }

        private void _InitializeRoot(Transform entityRoot)
        {
            Root = new GameObject(_GetRootName());
            Root.transform.SetParent(entityRoot, false);
        }

        private string _GetRootName()
        {
            return "[" + GetType().Name + "][" + Guid.ToString("D") + "]";
        }

        private void _RefreshRootName()
        {
            _CheckInitializingRoot();
            Root.name = _GetRootName();
        }

        private void _CheckInitializingRoot()
        {
            if (Root == null || LifecycleState != EntityLifecycleState.Initializing)
            {
                throw new InvalidOperationException("Entity initialization lost its root or is no longer initializing.");
            }
        }

        private void _UninitRoot()
        {
            var root = Root;
            Root = null;
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
        }
    }
}
