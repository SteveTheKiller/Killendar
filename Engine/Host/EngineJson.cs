using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>What the command line and the command pipe answer with. The property order and
    /// names are the wire format.</summary>
    internal sealed record AgendaRow(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("start")] string Start,
        [property: JsonPropertyName("end")] string End,
        [property: JsonPropertyName("allDay")] bool AllDay,
        [property: JsonPropertyName("location")] string Location,
        [property: JsonPropertyName("categories")] string Categories,
        [property: JsonPropertyName("recurring")] bool Recurring);

    internal sealed record AppointmentReceipt(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("start")] string Start,
        [property: JsonPropertyName("end")] string End,
        [property: JsonPropertyName("allDay")] bool AllDay);

    internal sealed record ErrorAnswer([property: JsonPropertyName("error")] string Error);

    /// <summary>The bytes a request is recognized by when it is sent twice, so these names and
    /// their order never change: calendars already hold fingerprints made from them.</summary>
    internal sealed record RequestFingerprint(string Title, DateTime Start, DateTime End, bool AllDay,
        string Location, string Description, string Categories);

    /// <summary>
    /// Every type the engine reads or writes as JSON, worked out when it is built. A native
    /// program has no reflection to do it at run time, where each of these calls would throw.
    /// </summary>
    [JsonSerializable(typeof(Dictionary<string, string>))]
    [JsonSerializable(typeof(CalendarEvent))]
    [JsonSerializable(typeof(List<CalendarEvent>))]
    [JsonSerializable(typeof(object[]))]
    [JsonSerializable(typeof(AgendaRow))]
    [JsonSerializable(typeof(AppointmentReceipt))]
    [JsonSerializable(typeof(ErrorAnswer))]
    [JsonSerializable(typeof(RequestFingerprint))]
    internal sealed partial class EngineTypes : JsonSerializerContext;

    /// <summary>The engine's JSON settings, apart from the generated class so its own types are ready first.</summary>
    internal static class EngineJson
    {
        internal static readonly JsonSerializerOptions Plain = new() { TypeInfoResolver = EngineTypes.Default };
        internal static readonly JsonSerializerOptions Indented = new() { TypeInfoResolver = EngineTypes.Default, WriteIndented = true };
        internal static readonly JsonSerializerOptions AnyCase = new() { TypeInfoResolver = EngineTypes.Default, PropertyNameCaseInsensitive = true };
        /// <summary>Deleted appointments and templates: only what can be read back.</summary>
        internal static readonly JsonSerializerOptions Stored = new() { TypeInfoResolver = EngineTypes.Default, IgnoreReadOnlyProperties = true };

        /// <summary>One of the types above, with these settings. A native build can follow a call that is given
        /// this, where one given only the settings could need any type.</summary>
        internal static JsonTypeInfo<T> For<T>(this JsonSerializerOptions settings) => (JsonTypeInfo<T>)settings.GetTypeInfo(typeof(T));

        internal static string Error(string message) => JsonSerializer.Serialize(new ErrorAnswer(message), Plain.For<ErrorAnswer>());
    }
}
