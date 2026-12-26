using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FullNames.Dynamic
{
    // The local generator and runtime use the same exact-name and context maps.
    // Every changed binary is checked against its input before it is returned.
    public sealed class SpeakerPatcher
    {
        private readonly Dictionary<string, string> names;
        private readonly Dictionary<string, Dictionary<string, string>> contexts;
        private const int Limit = 128 * 1024 * 1024;
        public SpeakerPatcher(string nameMap, string contextMap)
        {
            names = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(nameMap));
            contexts = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(contextMap))
                .ToDictionary(pair => Route(pair.Key), pair => pair.Value);
            foreach (var pair in names.Concat(contexts.Values.SelectMany(value => value)))
                Need(pair.Key.Length > 0 && pair.Value.Length > 0 && pair.Key.All(c => c >= 32 && c < 127) && pair.Value.All(c => c >= 32 && c < 127), "Invalid name mapping");
        }
        private static void Need(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }
        private static int U32(byte[] b, int p, bool big) => big ? BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p, 4)) : BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p, 4));
        private static int U16(byte[] b, int p, bool big) => big ? BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p, 2)) : BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p, 2));
        private static void Put(byte[] b, int p, int n, bool big)
        {
            if (big) BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(p, 4), n);
            else BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), n);
        }
        private static byte[] Word(int n, bool big) { var bytes = new byte[4]; Put(bytes, 0, n, big); return bytes; }
        private static int Align(int n, int unit = 4) => checked((n + unit - 1) / unit * unit);
        private static bool Zeros(ReadOnlySpan<byte> b) { foreach (byte value in b) if (value != 0) return false; return true; }
        private static bool Magic(byte[] b, string value) => b.Length >= 12 && b.AsSpan(8, 4).SequenceEqual(Encoding.ASCII.GetBytes(value));
        private static string Label(byte[] b, int start, int end) => Encoding.Latin1.GetString(b, start, end - start);
        private static string Route(string rel) => rel.Replace('\\', '/').ToUpperInvariant();
        private static bool IsIm(string rel)
        {
            string route = "/" + Route(rel);
            return route.Contains("/CAMP/CHAT/") || Path.GetFileNameWithoutExtension(rel).StartsWith("SCRIPTCHAT_", StringComparison.OrdinalIgnoreCase);
        }
        private static bool IsArchive(string extension) => extension is ".pak" or ".pac" or ".bin" or ".arc";
        public static bool IsCandidate(string rel) => Route(rel) == "FONT/SPEAKER.DAT" || Path.GetExtension(rel).ToLowerInvariant() is ".bmd" or ".bf" || IsArchive(Path.GetExtension(rel).ToLowerInvariant());
        private string Replacement(string label, string rel)
        {
            if (contexts.TryGetValue(Route(rel), out var map) && map.TryGetValue(label, out var special)) return special;
            return names.TryGetValue(label, out var replacement) ? replacement : label;
        }
        public byte[] Patch(string relative, byte[] data) => Patch(relative, data, 0);
        private byte[] Patch(string relative, byte[] data, int depth)
        {
            if (IsIm(relative) || data.Length > Limit) return data;
            var ext = Path.GetExtension(relative).ToLowerInvariant();
            if (Route(relative) == "FONT/SPEAKER.DAT") return SpeakerDat(data, relative);
            if (ext == ".bmd") return Bmd(data, relative);
            if (ext == ".bf") return Bf(data, relative);
            if (IsArchive(ext) && depth < 6) return Archive(data, relative, depth);
            return data;
        }
        private record NameField(int Offset, string Name);
        private record BmdHeader(bool Big, int Size, int Reloc, int RelocSize, int Dialogs, List<NameField> Names);
        private static BmdHeader ParseBmd(byte[] b)
        {
            Need(b.Length >= 48 && b[0] == 7 && (Magic(b, "MSG1") || Magic(b, "1GSM")), "Not MSG1");
            bool big = Magic(b, "1GSM");
            int size = U32(b, 4, big), reloc = U32(b, 16, big), relocSize = U32(b, 20, big), dialogs = U32(b, 24, big);
            Need(size >= 48 && size <= b.Length && Zeros(b.AsSpan(size)), "Bad MSG1 size or padding");
            Need(b[28] == 0 && U32(b, 12, big) == 0 && reloc > 0 && relocSize >= 0 && reloc <= size - relocSize, "Unsupported MSG1 header");
            Need(dialogs >= 0 && dialogs <= (reloc - 48) / 8, "Bad dialogue count");
            int header = 32 + dialogs * 8;
            Need(header + 16 <= reloc, "Bad speaker table header");
            int array = U32(b, header, big), count = U32(b, header + 4, big);
            Need(count >= 0 && U32(b, header + 8, big) == 0 && U32(b, header + 12, big) == 0, "Unsupported speaker table");
            var fields = new List<NameField>();
            if (count > 0)
            {
                int start = checked(32 + array);
                Need(array > 0 && start >= header + 16 && start <= reloc && count <= (reloc - start) / 4, "Bad speaker pointer array");
                for (int i = 0; i < count; i++)
                {
                    int field = start + i * 4, pos = checked(32 + U32(b, field, big));
                    Need(pos >= start + count * 4 && pos < reloc, "Bad speaker pointer");
                    int end = Array.IndexOf(b, (byte)0, pos, reloc - pos);
                    Need(end >= pos, "Unterminated speaker");
                    fields.Add(new NameField(field, Label(b, pos, end)));
                }
                for (int i = 0; i < dialogs; i++)
                {
                    int kind = U32(b, 32 + i * 8, big), offset = U32(b, 36 + i * 8, big);
                    Need(kind == 0 || kind == 1, "Unknown MSG1 dialogue type");
                    Need(offset == 0 || (32L + offset >= header + 16 && 32L + offset < start), "Dialogue overlaps speaker table");
                }
            }
            return new BmdHeader(big, size, reloc, relocSize, dialogs, fields);
        }
        private static List<int> DecodeRelocations(ReadOnlySpan<byte> table)
        {
            var result = new List<int>(); int pos = 32;
            for (int i = 0; i < table.Length; i++)
            {
                int value = table[i];
                if ((value & 7) == 7)
                {
                    for (int j = 0; j < 2 + (value >> 3); j++) { pos = checked(pos + 4); result.Add(pos); }
                }
                else
                {
                    int delta;
                    if ((value & 1) != 0) { Need(i + 1 < table.Length, "Truncated relocation"); delta = (value - 1) | (table[++i] << 8); }
                    else delta = value * 2;
                    Need(delta > 0 && delta % 4 == 0, "Bad relocation delta");
                    pos = checked(pos + delta); result.Add(pos);
                }
            }
            return result;
        }
        private static byte[] EncodeRelocations(List<int> fields)
        {
            var data = new List<byte>(); int previous = 32;
            foreach (int field in fields)
            {
                int delta = field - previous;
                Need(delta > 0 && delta <= 0xfffc && delta % 4 == 0, "Bad relocation delta");
                if (delta <= 508) data.Add((byte)(delta / 2));
                else { data.Add((byte)((delta & 255) + 1)); data.Add((byte)(delta >> 8)); }
                previous = field;
            }
            var result = data.ToArray(); Need(DecodeRelocations(result).SequenceEqual(fields), "Relocation verification failed"); return result;
        }
        private record Edit(int Start, int End, byte[] Data);
        private static IEnumerable<(int Start, int End)> OverrideSpans(byte[] b, int start, int end)
        {
            for (int p = start; p < end && b[p] != 0;)
            {
                int value = b[p];
                if (p + 1 < end && value == 0xf1 && b[p + 1] == 0x25)
                {
                    int stop = Array.IndexOf(b, (byte)10, p + 2, end - p - 2);
                    if (stop < 0) yield break;
                    yield return (p + 2, stop); p = stop + 1;
                }
                else if (value >= 0xf0) p += Math.Max(2, 2 * (value & 15));
                else p += value >= 0x80 ? 2 : 1;
            }
        }
        private byte[] Overrides(byte[] b, string relative, BmdHeader h)
        {
            if (b.AsSpan().IndexOf(new byte[] { 0xf1, 0x25 }) < 0) return b;
            var edits = new List<Edit>();
            for (int i = 0; i < h.Dialogs; i++)
            {
                int kind = U32(b, 32 + i * 8, h.Big), offset = U32(b, 36 + i * 8, h.Big);
                if (kind != 0 || offset == 0) continue;
                int header = checked(32 + offset);
                Need(header >= 32 && header <= h.Reloc - 28, "Invalid message header");
                int count = U16(b, header + 24, h.Big); if (count == 0) continue;
                int sizeField = checked(header + 28 + 4 * count);
                if (sizeField > h.Reloc - 4) continue;
                int textStart = sizeField + 4, textSize = U32(b, sizeField, h.Big);
                if (textSize < 0 || textSize > h.Reloc - textStart) continue;
                int textEnd = textStart + textSize;
                var pages = Enumerable.Range(0, count).Select(j => checked(32 + U32(b, header + 28 + 4 * j, h.Big))).ToList();
                if (!pages.SequenceEqual(pages.OrderBy(x => x)) || pages.Any(p => p < textStart || p >= textEnd)) continue;
                pages.Add(textEnd); int growth = 0;
                for (int j = 0; j < count; j++)
                    foreach (var span in OverrideSpans(b, pages[j], pages[j + 1]))
                    {
                        string old = Label(b, span.Start, span.End), replacement = Replacement(old, relative);
                        if (replacement == old) continue;
                        byte[] bytes = Encoding.ASCII.GetBytes(replacement);
                        edits.Add(new Edit(span.Start, span.End, bytes)); growth += bytes.Length - (span.End - span.Start);
                    }
                if (growth != 0)
                {
                    edits.Add(new Edit(sizeField, sizeField + 4, Word(textSize + growth, h.Big)));
                    int pad = (4 - growth % 4) % 4;
                    if (pad != 0) edits.Add(new Edit(textEnd, textEnd, new byte[pad]));
                }
            }
            if (edits.Count == 0) return b;
            edits = edits.OrderBy(e => e.Start).ThenBy(e => e.End).ToList();
            for (int i = 1; i < edits.Count; i++) Need(edits[i - 1].End <= edits[i].Start, "Overlapping overrides");
            int Shift(int p)
            {
                Need(!edits.Any(e => e.Start < p && p < e.End), "Relocation inside replacement");
                return checked(p + edits.Where(e => e.End <= p).Sum(e => e.Data.Length - (e.End - e.Start)));
            }
            var fields = DecodeRelocations(b.AsSpan(h.Reloc, h.RelocSize)); var moved = fields.Select(Shift).ToList();
            var newData = new List<byte>(b.AsSpan(0, h.Reloc).ToArray());
            foreach (var e in edits.AsEnumerable().Reverse()) { newData.RemoveRange(e.Start, e.End - e.Start); newData.InsertRange(e.Start, e.Data); }
            var adjusted = newData.ToArray();
            for (int i = 0; i < fields.Count; i++)
            {
                int field = fields[i], target = U32(b, field, h.Big);
                Need(field >= 32 && field <= h.Reloc - 4 && (target == 0 || target > 0 && target < h.Reloc - 32), "Relocation out of range");
                Put(adjusted, moved[i], target == 0 ? 0 : Shift(32 + target) - 32, h.Big);
            }
            var table = EncodeRelocations(moved); var result = adjusted.Concat(table).Concat(b.AsSpan(h.Reloc + h.RelocSize).ToArray()).ToArray();
            Put(result, 4, checked(h.Size + adjusted.Length - h.Reloc + table.Length - h.RelocSize), h.Big);
            Put(result, 16, adjusted.Length, h.Big); Put(result, 20, table.Length, h.Big); ParseBmd(result);
            // Undo only the intended changes, then compare all original dialogue bytes.
            var check = result.AsSpan(0, adjusted.Length).ToArray();
            for (int i = 0; i < fields.Count; i++) b.AsSpan(fields[i], 4).CopyTo(check.AsSpan(moved[i], 4));
            b.AsSpan(4, 4).CopyTo(check.AsSpan(4, 4)); b.AsSpan(16, 8).CopyTo(check.AsSpan(16, 8));
            var restored = new List<byte>(check);
            foreach (var e in edits.AsEnumerable().Reverse())
            {
                int pos = e.Start + edits.Where(x => x.Start < e.Start).Sum(x => x.Data.Length - (x.End - x.Start));
                Need(restored.GetRange(pos, e.Data.Length).SequenceEqual(e.Data), "Override verification failed");
                restored.RemoveRange(pos, e.Data.Length); restored.InsertRange(pos, b.AsSpan(e.Start, e.End - e.Start).ToArray());
            }
            Need(restored.SequenceEqual(b.AsSpan(0, h.Reloc).ToArray()), "Unrelated MSG1 content changed");
            return result;
        }
        private byte[] Bmd(byte[] original, string relative)
        {
            byte[] b = Overrides(original, relative, ParseBmd(original)); var h = ParseBmd(b);
            var prefix = b.AsSpan(0, h.Reloc).ToArray();
            var appended = new List<byte>(); var locations = new Dictionary<string, int>(); var modified = new List<int>();
            foreach (var field in h.Names)
            {
                string replacement = Replacement(field.Name, relative);
                if (replacement == field.Name) continue;
                if (!locations.TryGetValue(replacement, out int location))
                {
                    location = h.Reloc + appended.Count; locations.Add(replacement, location);
                    appended.AddRange(Encoding.ASCII.GetBytes(replacement)); appended.Add(0);
                }
                Put(prefix, field.Offset, location - 32, h.Big); modified.Add(field.Offset);
            }
            if (modified.Count == 0) return b;
            int reloc = Align(h.Reloc + appended.Count);
            appended.AddRange(new byte[reloc - h.Reloc - appended.Count]);
            Put(prefix, 4, h.Size + reloc - h.Reloc, h.Big); Put(prefix, 16, reloc, h.Big);
            var output = prefix.Concat(appended).Concat(b.AsSpan(h.Reloc).ToArray()).ToArray(); var parsed = ParseBmd(output);
            Need(parsed.RelocSize == h.RelocSize && output.AsSpan(reloc).SequenceEqual(b.AsSpan(h.Reloc)), "MSG1 relocation changed");
            Need(parsed.Names.Select(n => n.Name).SequenceEqual(h.Names.Select(n => Replacement(n.Name, relative))), "Speaker table verification failed");
            foreach (int offset in modified.Concat(new[] { 4, 16 })) b.AsSpan(offset, 4).CopyTo(prefix.AsSpan(offset, 4));
            Need(prefix.AsSpan().SequenceEqual(b.AsSpan(0, h.Reloc)), "Unrelated MSG1 bytes changed");
            return output;
        }
        private byte[] SpeakerDat(byte[] b, string relative)
        {
            Need(b.Length >= 48 && b.Length % 48 == 0, "Bad speaker lookup size"); var result = (byte[])b.Clone(); bool changed = false;
            for (int p = 0; p < b.Length; p += 48)
            {
                int id = U16(b, p, true), end = Array.IndexOf(b, (byte)0, p + 2, 46);
                Need(id > 0 && end > p + 2 && Zeros(b.AsSpan(end, p + 48 - end)), "Bad speaker lookup record");
                string old = Label(b, p + 2, end), replacement = old == "Okumura" && id == 2105 ? "Kunikazu Okumura" : Replacement(old, relative);
                if (old == replacement) continue;
                var bytes = Encoding.ASCII.GetBytes(replacement); Need(bytes.Length < 46, "Speaker lookup name too long");
                result.AsSpan(p + 2, 46).Clear(); bytes.CopyTo(result.AsSpan(p + 2)); changed = true;
            }
            return changed ? result : b;
        }
        private record Section(int Field, int Type, int Unit, int Count, int Start);
        private record FlowHeader(bool Big, int Size, List<Section> Sections);
        private static FlowHeader ParseBf(byte[] b)
        {
            Need(b.Length >= 32 && (Magic(b, "FLW0") || Magic(b, "0WLF")) && b[1] == 0, "Not supported BF");
            var candidates = new List<FlowHeader>();
            foreach (bool big in new[] { false, true })
            {
                int size = U32(b, 4, big), count = U32(b, 16, big);
                if (size >= 32 && size <= b.Length && count >= 1 && count <= 5 && 32 + count * 16 <= size && Zeros(b.AsSpan(size))) candidates.Add(new FlowHeader(big, size, new List<Section>()));
            }
            Need(candidates.Count == 1, "Ambiguous BF header"); var h = candidates[0]; int n = U32(b, 16, h.Big);
            for (int i = 0; i < n; i++)
            {
                int p = 32 + i * 16, type = U32(b, p, h.Big), unit = U32(b, p + 4, h.Big), count = U32(b, p + 8, h.Big), start = U32(b, p + 12, h.Big);
                Need(type >= 0 && type <= 4 && unit > 0 && count >= 0 && (count == 0 && start == 0 || start >= 32 + n * 16 && start <= h.Size && (long)start + (long)unit * count <= h.Size), "Bad BF section");
                h.Sections.Add(new Section(p, type, unit, count, start));
            }
            Need(h.Sections.Select(s => s.Type).Distinct().Count() == n, "Duplicate BF section");
            var sorted = h.Sections.Where(s => s.Count > 0).OrderBy(s => s.Start).ToArray();
            for (int i = 1; i < sorted.Length; i++) Need(sorted[i - 1].Start + (long)sorted[i - 1].Unit * sorted[i - 1].Count <= sorted[i].Start, "Overlapping BF sections");
            return h;
        }
        private byte[] Bf(byte[] b, string relative)
        {
            var h = ParseBf(b); var section = h.Sections.FirstOrDefault(s => s.Type == 3 && s.Count > 0);
            if (section == null) return b;
            Need(section.Unit == 1, "Unsupported BF message section");
            byte[] original = b.AsSpan(section.Start, section.Count).ToArray(), patched = Bmd(original, relative);
            if (ReferenceEquals(original, patched)) return b;
            int end = section.Start + section.Count, grow = Align(patched.Length - original.Length, 16);
            var result = b.AsSpan(0, section.Start).ToArray().Concat(patched).Concat(new byte[grow - (patched.Length - original.Length)]).Concat(b.AsSpan(end).ToArray()).ToArray();
            Put(result, 4, h.Size + grow, h.Big); Put(result, section.Field + 8, patched.Length, h.Big);
            foreach (var s in h.Sections.Where(s => s.Type != 3 && s.Start >= end)) Put(result, s.Field + 12, s.Start + grow, h.Big);
            var parsed = ParseBf(result);
            foreach (var s in h.Sections.Where(s => s.Type != 3 && s.Count > 0))
            {
                var next = parsed.Sections.Single(x => x.Type == s.Type);
                Need(result.AsSpan(next.Start, s.Unit * s.Count).SequenceEqual(b.AsSpan(s.Start, s.Unit * s.Count)), "Unrelated BF section changed");
            }
            return result;
        }
        private record Member(string Name, int Start, int Length);
        private record ArchiveHeader(bool Uncounted, bool Big, int RecordSize, List<Member> Members);
        private static string MemberName(byte[] record, int start, int width, bool uncounted)
        {
            int end = Array.IndexOf(record, (byte)0, start, width);
            if (end < 0) end = start + width;
            Need(end > start && record.AsSpan(start, end - start).ToArray().All(x => x >= 32 && x < 127), "Invalid archive member name");
            if (uncounted) Need(Zeros(record.AsSpan(end, start + width - end)), "Invalid archive name padding");
            string name = Label(record, start, end).Replace('\\', '/');
            if (uncounted && name.StartsWith("data/crossword_") && (name.EndsWith(".bmd ") || name.EndsWith(".dat "))) name = name.TrimEnd(' ');
            Need(name.Split('/').All(part => part.Length > 0 && part != "." && part != ".." && part.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|' }) < 0 && !part.EndsWith('.') && !part.EndsWith(' ')), "Unsafe archive member name");
            return name;
        }
        private static ArchiveHeader ParseArchive(byte[] data)
        {
            var matches = new List<ArchiveHeader>();
            if (data.Length >= 4)
                foreach (bool big in new[] { false, true })
                    foreach (int width in new[] { 24, 32 })
                    {
                        int count = U32(data, 0, big), size = width + 4;
                        if (count < 1 || count > 100000 || 4L + (long)count * size > data.Length) continue;
                        try
                        {
                            int pos = 4; var members = new List<Member>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < count; i++)
                            {
                                Need(pos <= data.Length - size, "Truncated archive record");
                                string name = MemberName(data, pos, width, false); int length = U32(data, pos + width, big); int start = pos + size;
                                Need(length >= 0 && length <= data.Length - start && seen.Add(name), "Bad archive member");
                                members.Add(new Member(name, start, length)); pos = start + length;
                            }
                            if (data.Length - pos <= 15 && Zeros(data.AsSpan(pos))) matches.Add(new ArchiveHeader(false, big, size, members));
                        }
                        catch (InvalidDataException) { }
                    }
            if (matches.Count == 1) return matches[0];
            Need(matches.Count == 0, "Ambiguous archive");
            var entries = new List<Member>(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int pos = 0; pos <= data.Length - 256;)
            {
                if (Zeros(data.AsSpan(pos, 256)))
                {
                    Need(entries.Count > 0 && data.Length - pos == 256, "Invalid archive terminator");
                    return new ArchiveHeader(true, false, 256, entries);
                }
                string name = MemberName(data, pos, 252, true); int length = U32(data, pos + 252, false); int start = pos + 256;
                Need(length >= 0 && length <= data.Length - start && names.Add(name), "Bad archive member");
                int end = start + length; pos = Align(end, 64);
                Need(pos <= data.Length && Zeros(data.AsSpan(end, pos - end)), "Bad archive padding");
                entries.Add(new Member(name, start, length));
            }
            throw new InvalidDataException("Unsupported archive");
        }
        private static byte[] StripPadding(byte[] data)
        {
            if (data.Length < 32) return data;
            bool big = Magic(data, "1GSM") || Magic(data, "FLW0");
            if (!big && !Magic(data, "MSG1") && !Magic(data, "0WLF")) return data;
            int size = U32(data, 4, big);
            return size >= 32 && size < data.Length && data.Length == Align(size, 32) ? data.AsSpan(0, size).ToArray() : data;
        }
        private byte[] Archive(byte[] data, string relative, int depth)
        {
            if (data.AsSpan().IndexOf("MSG1"u8) < 0 && data.AsSpan().IndexOf("1GSM"u8) < 0 && data.AsSpan().IndexOf("FLW0"u8) < 0 && data.AsSpan().IndexOf("0WLF"u8) < 0) return data;
            var h = ParseArchive(data); var replacements = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in h.Members)
            {
                string path = relative + "/" + member.Name;
                if (!IsCandidate(path) || member.Length > Limit) continue;
                byte[] bytes = data.AsSpan(member.Start, member.Length).ToArray();
                if (!IsArchive(Path.GetExtension(path).ToLowerInvariant())) bytes = StripPadding(bytes);
                byte[] patched = Patch(path, bytes, depth + 1);
                if (!ReferenceEquals(bytes, patched)) replacements.Add(member.Name, patched);
            }
            if (replacements.Count == 0) return data;
            bool pad = !h.Uncounted && h.Members.All(m => m.Length % 32 == 0);
            using var output = new MemoryStream(); var expected = new List<byte[]>();
            if (!h.Uncounted) output.Write(data, 0, 4);
            foreach (var member in h.Members)
            {
                byte[] payload;
                if (!replacements.TryGetValue(member.Name, out payload)) payload = data.AsSpan(member.Start, member.Length).ToArray();
                else if (pad) Array.Resize(ref payload, Align(payload.Length, 32));
                byte[] record = data.AsSpan(member.Start - h.RecordSize, h.RecordSize).ToArray();
                Put(record, h.RecordSize - 4, payload.Length, h.Big); output.Write(record); output.Write(payload);
                if (h.Uncounted) output.Write(new byte[Align((int)output.Length, 64) - output.Length]);
                expected.Add(payload);
            }
            var last = h.Members.Last(); int end = last.Start + last.Length;
            if (h.Uncounted) end = Align(end, 64);
            output.Write(data, end, data.Length - end); var result = output.ToArray(); var parsed = ParseArchive(result);
            Need(parsed.Members.Select(m => m.Name).SequenceEqual(h.Members.Select(m => m.Name)), "Archive member order changed");
            for (int i = 0; i < parsed.Members.Count; i++)
                Need(result.AsSpan(parsed.Members[i].Start, parsed.Members[i].Length).SequenceEqual(expected[i]), "Archive payload verification failed");
            return result;
        }
    }
}
