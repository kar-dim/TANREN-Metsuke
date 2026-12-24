using System.Text.Json;

namespace TANREN_Metsuke.Services;

// shared JSON options, upper/lower case in the property names doesn't matter
public static class JsonDefaults
{
    public static readonly JsonSerializerOptions CaseInsensitive = new() { PropertyNameCaseInsensitive = true };
}
