using System;
using System.Collections.Generic;
using DE.Share.DataFramework.DataDescribe;
using ExcelDataReader;

namespace DE.Share.DataFramework.DataProvider
{
    internal sealed class ExcelDataTableReader : IDataTableReader, IDisposable
    {
        private IExcelDataReader reader;
        private readonly DataTableDescribe describe;
        private readonly int[] columnMap;
        private readonly string[] headers;
        private readonly bool[] boundColumns;
        private bool disposed;
        private bool hasCurrentRow;

        public ExcelDataTableReader(IExcelDataReader reader, string sourcePath, DataTableDescribe describe)
        {
            this.reader = reader;
            this.describe = describe;
            SourcePath = sourcePath;
            SheetName = describe.SheetName;
            SelectWorksheet();
            if (reader.MergeCells != null && reader.MergeCells.Length > 0)
            {
                throw Error("Merged cells are not supported in data worksheets.");
            }
            if (!reader.Read())
            {
                throw Error("The worksheet has no header row.");
            }
            RowNumber = reader.Depth + 1L;
            headers = new string[reader.FieldCount];
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < headers.Length; index++)
            {
                CheckCellError(index, null);
                object value = reader.GetValue(index);
                if (value == null || value is string empty && empty.Length == 0)
                {
                    continue;
                }
                if (!(value is string name) || string.IsNullOrWhiteSpace(name))
                {
                    throw Error($"Column {index + 1} must have a non-blank text header.");
                }
                if (indices.ContainsKey(name))
                {
                    throw Error("Duplicate column header.", name);
                }
                indices.Add(name, index);
                headers[index] = name;
            }
            columnMap = new int[describe.Columns.Count];
            boundColumns = new bool[headers.Length];
            for (int index = 0; index < columnMap.Length; index++)
            {
                string name = describe.Columns[index].ColumnName;
                if (!indices.TryGetValue(name, out columnMap[index]))
                {
                    throw Error("Required column is missing.", name);
                }
                boundColumns[columnMap[index]] = true;
            }
        }

        public string SourcePath { get; }
        public string SheetName { get; }
        public long RowNumber { get; private set; }

        public void Reset()
        {
            ThrowIfDisposed();
            hasCurrentRow = false;
            RowNumber = 0;
            reader.Reset();
            SelectWorksheet();
            if (!reader.Read())
            {
                throw Error("The worksheet has no header row.");
            }
            RowNumber = reader.Depth + 1L;
        }

        public bool Read()
        {
            ThrowIfDisposed();
            hasCurrentRow = false;
            while (reader.Read())
            {
                RowNumber = reader.Depth + 1L;
                bool nonempty = false;
                for (int index = 0; index < reader.FieldCount; index++)
                {
                    string header = index < headers.Length ? headers[index] : null;
                    if (reader.GetCellError(index).HasValue)
                    {
                        if (header == null || boundColumns[index])
                        {
                            CheckCellError(index, header);
                        }
                        nonempty = true;
                        continue;
                    }
                    object value = reader.GetValue(index);
                    if (value == null || value is string text && text.Length == 0)
                    {
                        continue;
                    }
                    nonempty = true;
                    if (header == null)
                    {
                        throw Error($"Column {index + 1} contains data but has no header.");
                    }
                }
                if (nonempty)
                {
                    hasCurrentRow = true;
                    return true;
                }
            }
            return false;
        }

        public bool IsNull(int columnIndex)
        {
            object value = GetValue(columnIndex);
            return value == null || value is string text && text.Length == 0;
        }

        public int GetInt32(int columnIndex)
        {
            return (int)ExcelValueConverter.GetInteger(GetValue(columnIndex), typeof(int));
        }

        public uint GetUInt32(int columnIndex)
        {
            return (uint)ExcelValueConverter.GetInteger(GetValue(columnIndex), typeof(uint));
        }

        public long GetInt64(int columnIndex)
        {
            return (long)ExcelValueConverter.GetInteger(GetValue(columnIndex), typeof(long));
        }

        public ulong GetUInt64(int columnIndex)
        {
            return (ulong)ExcelValueConverter.GetInteger(GetValue(columnIndex), typeof(ulong));
        }

        public float GetSingle(int columnIndex)
        {
            return ExcelValueConverter.GetSingle(GetValue(columnIndex));
        }

        public double GetDouble(int columnIndex)
        {
            return ExcelValueConverter.GetDouble(GetValue(columnIndex));
        }

        public bool GetBoolean(int columnIndex)
        {
            return ExcelValueConverter.GetBoolean(GetValue(columnIndex));
        }

        public string GetString(int columnIndex)
        {
            return ExcelValueConverter.GetString(GetValue(columnIndex));
        }

        public TEnum GetEnum<TEnum>(int columnIndex) where TEnum : struct, Enum
        {
            return ExcelValueConverter.GetEnum<TEnum>(GetValue(columnIndex));
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            hasCurrentRow = false;
            var ownedReader = reader;
            reader = null;
            ownedReader.Dispose();
        }

        private void SelectWorksheet()
        {
            while (!string.Equals(reader.Name, SheetName, StringComparison.Ordinal))
            {
                if (!reader.NextResult())
                {
                    throw Error("The specified worksheet does not exist.");
                }
            }
        }

        private object GetValue(int index)
        {
            ThrowIfDisposed();
            if (!hasCurrentRow)
            {
                throw new InvalidOperationException("Call Read successfully before reading a cell.");
            }
            if (index < 0 || index >= columnMap.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            int physicalIndex = columnMap[index];
            CheckCellError(physicalIndex, describe.Columns[index].ColumnName);
            return reader.GetValue(physicalIndex);
        }

        private void CheckCellError(int index, string column)
        {
            var error = reader.GetCellError(index);
            if (error.HasValue)
            {
                throw Error($"The cell contains Excel error '{error.Value}'.", column);
            }
        }

        private DataLoadException Error(string message, string columnName = null, Exception innerException = null)
        {
            return new DataLoadException(message, SourcePath, SheetName, RowNumber, columnName, innerException);
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(ExcelDataTableReader));
            }
        }
    }
}
