using System;

namespace DE.Share.DataFramework
{
    /// <summary>相对 Json 的无扩展名路径。集合指向主键目录，单例指向固定 JSON 文件。</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class JsonConfigAttribute : Attribute
    {
        public JsonConfigAttribute(string directory)
        {
            Directory = directory;
        }

        public string Directory { get; }
        public bool Singleton { get; set; }
        public string Key { get; set; } = "Id";
    }
}
