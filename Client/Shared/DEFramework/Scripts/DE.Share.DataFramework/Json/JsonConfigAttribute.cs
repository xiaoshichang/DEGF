using System;

namespace DE.Share.DataFramework
{
    /// <summary>为配置类生成同名 Loader。目录相对 Json，文件名为正整数主键。</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class JsonConfigAttribute : Attribute
    {
        public JsonConfigAttribute(string directory)
        {
            Directory = directory;
        }

        public string Directory { get; }
        public string Key { get; set; } = "Id";
    }
}
