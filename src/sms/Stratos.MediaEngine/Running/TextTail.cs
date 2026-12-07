// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>Keeps the last characters of a text of any length in a fixed ring buffer (FFmpeg's error output: the end says why it failed).</summary>
/// <param name="capacity">How many characters are kept; more than 0.</param>
internal sealed class TextTail(int capacity)
{
    private readonly char[] _buffer = new char[capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity))];
    private readonly Lock _lock = new();
    private int _start;
    private int _count;

    /// <summary>Gets a value indicating whether characters were dropped from the front.</summary>
    public bool Dropped { get; private set; }

    /// <summary>Adds characters at the end, dropping the oldest ones beyond the capacity.</summary>
    /// <param name="text">The characters.</param>
    public void Append(ReadOnlySpan<char> text)
    {
        lock (_lock)
        {
            if (text.Length >= _buffer.Length)
            {
                Dropped |= _count > 0 || text.Length > _buffer.Length;
                text[^_buffer.Length..].CopyTo(_buffer);
                _start = 0;
                _count = _buffer.Length;
                return;
            }

            foreach (var c in text)
            {
                var end = (_start + _count) % _buffer.Length;
                _buffer[end] = c;
                if (_count == _buffer.Length)
                {
                    _start = (_start + 1) % _buffer.Length;
                    Dropped = true;
                }
                else
                {
                    _count++;
                }
            }
        }
    }

    /// <summary>Returns the kept characters, oldest first.</summary>
    /// <returns>The tail of the text.</returns>
    public override string ToString()
    {
        lock (_lock)
        {
            var first = Math.Min(_count, _buffer.Length - _start);
            return string.Concat(_buffer.AsSpan(_start, first), _buffer.AsSpan(0, _count - first));
        }
    }
}
