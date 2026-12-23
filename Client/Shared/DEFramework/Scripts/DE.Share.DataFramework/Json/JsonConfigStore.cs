using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace DE.Share.DataFramework
{
    /// <summary>生成的 Loader 共用的文件操作。运行时从 Excel 同级目录读取，编辑器显式传入工程数据目录。</summary>
    public sealed class JsonConfigStore<T> where T : class
    {
        private readonly string _relativeDirectory;
        private readonly string _singletonFileName;
        private readonly Func<T, int> _key;
        private readonly Action<T> _validate;

        public JsonConfigStore(string relativeDirectory, Func<T, int> key, Action<T> validate)
        {
            _relativeDirectory = relativeDirectory;
            _key = key;
            _validate = validate;
        }

        public JsonConfigStore(string relativeFilePath, Action<T> validate)
        {
            _relativeDirectory = Path.GetDirectoryName(relativeFilePath);
            _singletonFileName = Path.GetFileName(relativeFilePath);
            _validate = validate;
        }

        public string GetDirectory(string dataRoot)
        {
            dataRoot ??= Path.Combine(DataRuntime.RootDirectory, "..");
            return Path.GetFullPath(Path.Combine(dataRoot, _relativeDirectory));
        }

        private static string FileName(int id)
        {
            if (id <= 0)
            {
                throw new InvalidDataException($"Invalid {typeof(T).Name} ID: {id}. Expected a positive integer.");
            }
            return id.ToString(CultureInfo.InvariantCulture) + ".json";
        }

        public string GetFilePath(int id, string dataRoot) => Path.Combine(GetDirectory(dataRoot), FileName(id));

        public string GetFilePath(string dataRoot) => Path.Combine(GetDirectory(dataRoot), _singletonFileName);

        public IEnumerable<string> EnumerateFiles(string dataRoot) =>
            Directory.EnumerateFiles(GetDirectory(dataRoot), "*.json").OrderBy(path => path, StringComparer.Ordinal);

        public SortedList<int, T> LoadAll(string dataRoot)
        {
            var result = new SortedList<int, T>();
            foreach (string path in EnumerateFiles(dataRoot))
            {
                var config = Read(path);
                int id = _key(config);
                if (result.ContainsKey(id))
                {
                    throw new InvalidDataException($"Duplicate {typeof(T).Name} ID {id} in '{path}'.");
                }
                result.Add(id, config);
            }
            if (result.Count == 0)
            {
                throw new InvalidDataException($"No JSON configurations found in '{GetDirectory(dataRoot)}'.");
            }
            return result;
        }

        public T Read(string path)
        {
            using var stream = File.OpenRead(path);
            try
            {
                return Decode(stream, Path.GetFileName(path));
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException($"{path}: {ex.Message}", ex);
            }
        }

        public T Deserialize(string json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json), false);
            return Decode(stream, null);
        }

        private T Decode(Stream stream, string fileName)
        {
            T config;
            try
            {
                config = (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
            }
            catch (Exception ex) when (ex is SerializationException || ex is XmlException || ex is FormatException || ex is OverflowException)
            {
                throw new InvalidDataException(ex.Message, ex);
            }
            Check(config, fileName);
            return config;
        }

        private void Check(T config, string fileName)
        {
            if (config == null)
            {
                throw new InvalidDataException($"{typeof(T).Name} cannot be null.");
            }
            string expected = _singletonFileName ?? FileName(_key(config));
            if (fileName != null && fileName != expected)
            {
                throw new InvalidDataException($"Expected file name '{expected}' for {typeof(T).Name}.");
            }
            _validate(config);
        }

        public string Validate(T config)
        {
            try
            {
                Check(config, null);
                return null;
            }
            catch (InvalidDataException ex)
            {
                return ex.Message;
            }
        }

        public string Serialize(T config)
        {
            Check(config, null);
            using var stream = new MemoryStream();
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, false, true, "  "))
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(writer, config);
            }
            return Encoding.UTF8.GetString(stream.ToArray()).Replace("\\/", "/").Replace("\r\n", "\n") + "\n";
        }

        public void Save(T config, string dataRoot)
        {
            string json = Serialize(config);
            string path = _singletonFileName != null ? GetFilePath(dataRoot) : GetFilePath(_key(config), dataRoot);
            if (_singletonFileName == null) Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (_singletonFileName != null || File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            finally
            {
                File.Delete(temp);
            }
        }
    }
}
