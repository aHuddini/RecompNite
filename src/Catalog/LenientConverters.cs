using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RecompNite.Catalog
{
    // The catalog is hand-fed by many authors: a field that is usually an object or list is sometimes
    // a bare string or an empty array. These read the shapes seen in practice and drop the rest.
    public class LenientStringListConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(List<string>);
        public override bool CanWrite => false;

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            var token = JToken.Load(reader);
            switch (token.Type)
            {
                case JTokenType.String: return new List<string> { (string)token };
                case JTokenType.Array:
                    var list = new List<string>();
                    foreach (var item in token)
                        if (item is JValue v && v.Value != null) list.Add(v.ToString());
                    return list;
                default: return null;
            }
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
    }

    public class LenientStringMapConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(Dictionary<string, string>);
        public override bool CanWrite => false;

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            var token = JToken.Load(reader);
            var map = new Dictionary<string, string>();
            if (token is JObject obj)
                foreach (var p in obj.Properties())
                    if (p.Value is JValue v && v.Value != null) map[p.Name] = v.ToString();
            return map;
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
    }
}
