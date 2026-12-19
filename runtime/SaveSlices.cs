using System;
using System.Collections.Generic;
using System.Text;

namespace Apocars
{
    // ES3 JSON can contain repeated keys and nonstandard dictionary keys. Do
    // not round-trip the vehicle records through a general JSON serializer.
    internal struct SaveSlice
    {
        internal readonly byte[] Data;
        internal readonly int Start, End;
        internal SaveSlice(byte[] bytes, int start, int end)
        {
            Data = bytes;
            Start = SkipSpace(bytes, start, end);
            End = end;
        }

        internal int First => Start < End ? Data[Start] : -1;
        private static int SkipSpace(byte[] data, int i, int end)
        {
            while (i < end && (data[i] == 32 || data[i] == 10 || data[i] == 13 || data[i] == 9)) i++;
            return i;
        }

        private int StringEnd(int i)
        {
            while (++i < End)
            {
                if (Data[i] == '"') return i+1;
                if (Data[i] == '\\') i++;
            }
            throw new FormatException("Incomplete string");
        }

        private int ValueEnd(int i)
        {
            if (i >= End) throw new FormatException("Missing value");
            if (Data[i] == '"') return StringEnd(i);
            if (Data[i] == '{' || Data[i] == '[')
            {
                int depth = 1;
                while (++i < End)
                {
                    byte c = Data[i];
                    if (c == '"') i = StringEnd(i)-1;
                    else if (c == '{' || c == '[') depth++;
                    else if ((c == '}' || c == ']') && --depth == 0) return i+1;
                }
                throw new FormatException("Incomplete collection");
            }
            int start = i;
            while (i < End && Data[i] > 32 && Data[i] != ',' && Data[i] != '}' && Data[i] != ']') i++;
            if (i == start) throw new FormatException("Empty scalar");
            return i;
        }

        internal string Text()
        {
            if (First < 0) return null;
            if (First == '"') return Encoding.UTF8.GetString(Data, Start+1, End-Start-2);
            return Encoding.UTF8.GetString(Data, Start, End-Start);
        }

        private bool Matches(int start, int end, string key)
        {
            if (end-start != key.Length+2) return false;
            for (int j=0; j<key.Length; j++) if (key[j] != Data[start+1+j]) return false;
            return true;
        }

        // Read a member without decoding its name or allocating a JSON tree.
        private bool Member(ref int i, out int key, out int stop, out int value)
        {
            bool first = i == Start+1;
            i = SkipSpace(Data, i, End);
            if (!first && i < End && Data[i] != '}')
            {
                if (Data[i] != ',') throw new FormatException("Expected comma");
                i = SkipSpace(Data,i+1,End);
            }
            key = stop = value = i;
            if (i >= End || Data[i] != '"') return false;
            stop = StringEnd(i);
            i = SkipSpace(Data, stop, End);
            if (i >= End || Data[i] != ':') throw new FormatException("Expected colon");
            value = SkipSpace(Data, i+1, End);
            return true;
        }

        internal SaveSlice Field(string key, bool tail = false)
        {
            if (First != '{') return default;
            int i = Start+1;
            while (Member(ref i, out int k, out int stop, out int value))
            {
                bool match = Matches(k,stop,key);
                if (match && tail) return new SaveSlice(Data,value,End);
                i = ValueEnd(value);
                if (match) return new SaveSlice(Data,value,i);
            }
            return default;
        }

        // An ES3 prefab may have thousands of local references. Walk past
        // that dictionary once for all fields instead of once per property.
        internal void VehicleFields(out SaveSlice type, out SaveSlice prefab, out SaveSlice tag, out SaveSlice name)
        {
            type = prefab = tag = name = default;
            int i = Start+1;
            while (Member(ref i, out int k, out int stop, out int value))
            {
                i = ValueEnd(value);
                var field = new SaveSlice(Data,value,i);
                if (Matches(k,stop,"__type")) type = field;
                else if (Matches(k,stop,"es3Prefab")) prefab = field;
                else if (Matches(k,stop,"tag")) tag = field;
                else if (Matches(k,stop,"name")) name = field;
                if (type.First >= 0 && prefab.First >= 0 && tag.First >= 0 && name.First >= 0) break;
            }
        }

        internal List<SaveSlice> Items(out SaveSlice array)
        {
            if (First != '[') throw new FormatException("Expected array");
            var result = new List<SaveSlice>();
            int i = SkipSpace(Data, Start+1, End);
            while (i < End && Data[i] != ']')
            {
                int stop = ValueEnd(i);
                result.Add(new SaveSlice(Data, i, stop));
                i = SkipSpace(Data, stop, End);
                if (i >= End || Data[i] != ',') break;
                i = SkipSpace(Data, i+1, End);
                if (i < End && Data[i] == ']') throw new FormatException("Trailing comma");
            }
            if (i >= End || Data[i] != ']')
                throw new FormatException("Unexpected end of array");
            int after = SkipSpace(Data,i+1,End);
            if (after >= End || (Data[after] != '}' && Data[after] != ','))
                throw new FormatException("Invalid array member");
            array = new SaveSlice(Data, Start, i+1);
            return result;
        }

        // Copy only on a confirmed removal. The original memory cache stays intact.
        internal byte[] ReplaceItems(List<SaveSlice> kept)
        {
            int length = Data.Length - (End-Start) + 2 + Math.Max(0,kept.Count-1);
            foreach (var item in kept) length += item.End-item.Start;
            var bytes = new byte[length];
            Buffer.BlockCopy(Data,0,bytes,0,Start);
            int i = Start;
            bytes[i++] = (byte)'[';
            foreach (var item in kept)
            {
                if (i > Start+1) bytes[i++] = (byte)',';
                Buffer.BlockCopy(Data,item.Start,bytes,i,item.End-item.Start);
                i += item.End-item.Start;
            }
            bytes[i++] = (byte)']';
            Buffer.BlockCopy(Data,End,bytes,i,Data.Length-End);
            return bytes;
        }
    }
}
