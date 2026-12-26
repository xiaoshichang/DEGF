using System;
using System.Globalization;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    // 加载时解析为固定的定点数运算。运行时只可按索引读本次施法的局部变量。
    internal sealed class AbilityExpression
    {
        private readonly string _text;
        private readonly AbilityVariableSlots _slots;
        private int _pos;
        private delegate FixedPoint Value(AbilityLocalValue[] values);
        private readonly Value _evaluate;

        internal AbilityExpression(string text, AbilityVariableSlots slots)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 192) throw new InvalidDataException("表达式为空或超过 192 字符。");
            _text = text;
            _slots = slots;
            _evaluate = Parse(1);
            Skip();
            if (_pos != text.Length) throw Error();
        }

        internal bool TryEvaluate(AbilityLocalValue[] values, out FixedPoint result)
        {
            try
            {
                result = _evaluate(values);
                return true;
            }
            catch (ArithmeticException)
            {
                // 运行时除零或溢出使当前节点失败，允许选择节点接管。
                result = default;
                return false;
            }
        }

        private InvalidDataException Error() => new($"表达式「{_text}」第 {_pos + 1} 个字符附近无效。");
        private void Skip()
        {
            while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos])) ++_pos;
        }

        private bool Take(string token)
        {
            Skip();
            if (_text.Length - _pos < token.Length || string.CompareOrdinal(_text, _pos, token, 0, token.Length) != 0) return false;
            _pos += token.Length;
            return true;
        }

        private static readonly string[][] Operators =
        {
            Array.Empty<string>(), new[] { "||" }, new[] { "&&" }, new[] { "==", "!=" },
            new[] { "<=", ">=", "<", ">" }, new[] { "+", "-" }, new[] { "*", "/" }
        };

        private Value Parse(int level)
        {
            if (level == Operators.Length) return Atom();
            var left = Parse(level + 1);
            while (true)
            {
                string op = null;
                foreach (string candidate in Operators[level])
                    if (Take(candidate)) { op = candidate; break; }
                if (op == null) return left;
                var a = left;
                var b = Parse(level + 1);
                left = op switch
                {
                    "+" => x => a(x) + b(x),
                    "-" => x => a(x) - b(x),
                    "*" => x => a(x) * b(x),
                    "/" => x => a(x) / b(x),
                    "<" => x => a(x) < b(x) ? 1 : 0,
                    ">" => x => a(x) > b(x) ? 1 : 0,
                    "<=" => x => a(x) <= b(x) ? 1 : 0,
                    ">=" => x => a(x) >= b(x) ? 1 : 0,
                    "==" => x => a(x) == b(x) ? 1 : 0,
                    "!=" => x => a(x) != b(x) ? 1 : 0,
                    "&&" => x => a(x) != 0 && b(x) != 0 ? 1 : 0,
                    "||" => x => a(x) != 0 || b(x) != 0 ? 1 : 0,
                    _ => throw Error()
                };
            }
        }

        private Value Atom()
        {
            if (Take("("))
            {
                var value = Parse(1);
                if (!Take(")")) throw Error();
                return value;
            }
            if (Take("-")) { var operand = Atom(); return x => -operand(x); }
            if (Take("!")) { var operand = Atom(); return x => operand(x) == 0 ? 1 : 0; }
            int start = _pos;
            while (_pos < _text.Length && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] is '_' or '.')) ++_pos;
            if (start == _pos) throw Error();
            string word = _text.Substring(start, _pos - start);
            if (char.IsLetter(word[0]) || word[0] == '_')
            {
                int index = _slots.Require(word, AbilityVariableType.Number);
                return x => x[index].Number;
            }
            if (!decimal.TryParse(word, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                || number > int.MaxValue || decimal.Round(number, 4) != number) throw Error();
            var constant = (FixedPoint)number;
            return _ => constant;
        }
    }
}
