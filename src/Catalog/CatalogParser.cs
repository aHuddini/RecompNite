using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RecompNite.Catalog
{
    public class CatalogFormatException : Exception
    {
        public CatalogFormatException(string message, Exception inner = null) : base(message, inner) { }
    }

    public static class CatalogParser
    {
        private const int SupportedVersion = 1;

        public static RlCatalog Parse(string json)
        {
            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentNullException)
            {
                throw new CatalogFormatException("The catalog is not valid JSON.", ex);
            }

            if (!int.TryParse(root["catalogVersion"]?.ToString(), out var version) || version != SupportedVersion)
                throw new CatalogFormatException("Unsupported catalog version: " + root["catalogVersion"]);
            if (!(root["apps"] is JArray))
                throw new CatalogFormatException("The catalog has no apps list.");

            try
            {
                return root.ToObject<RlCatalog>();
            }
            catch (JsonException ex)
            {
                throw new CatalogFormatException("The catalog could not be read.", ex);
            }
        }
    }
}
