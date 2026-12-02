namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>Loading Prefab 根节点上的视图契约；实例及资源由 UIManager 管理。</summary>
    public interface ILoadingView
    {
        void Show(object args);
        void SetProgress(float progress);
        void Hide();
    }
}
