namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>打开一个 Loading 视图所需的资源路径和业务参数。</summary>
    public readonly struct LoadingRequest
    {
        public LoadingRequest(string resourcePath, object args = null)
        {
            ResourcePath = resourcePath;
            Args = args;
        }

        public string ResourcePath { get; }
        public object Args { get; }
    }
}
