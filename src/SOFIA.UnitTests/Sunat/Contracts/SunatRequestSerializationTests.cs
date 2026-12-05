using System.Text.Json;
using FluentAssertions;
using SOFIA.Application.Sunat.Contracts;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Sunat.Contracts;

public class SunatRequestSerializationTests
{
    private static readonly SunatLine Line = new("P1", "Producto", "NIU", 2m, 11.80m, SunatTaxTypes.Taxed);

    private static string[] Properties(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name)];

    [Fact]
    public void Serialize_InvoiceWithEveryField_UsesTheNamesOfTheApi()
    {
        var request = new SunatInvoiceRequest
        {
            ExternalId = "sale-1",
            DocumentType = SunatDocumentTypes.Factura,
            Series = "F001",
            Number = 7,
            IssueDate = new DateOnly(2026, 12, 4),
            IssueTime = new TimeOnly(9, 5, 3),
            Currency = "PEN",
            PricesIncludeIgv = true,
            Customer = new SunatCustomer("6", "number", "Cliente SAC", "Av. Uno 1"),
            PaymentTerms = SunatPaymentTerms.Cash,
            Branch = new SunatBranch("Centro", "Av. Dos 2", "0001"),
            Lines = [Line]
        };

        using var json = JsonDocument.Parse(SunatJson.Serialize(request));
        var root = json.RootElement;

        _ = Properties(root).Should().BeEquivalentTo(
            "externalId", "documentType", "series", "number", "issueDate", "issueTime", "currency", "pricesIncludeIgv",
            "customer", "paymentTerms", "branch", "lines");
        _ = root.GetProperty("issueDate").GetString().Should().Be("2026-12-04");
        _ = root.GetProperty("issueTime").GetString().Should().Be("09:05:03");
        _ = Properties(root.GetProperty("customer")).Should().BeEquivalentTo("documentType", "documentNumber", "name", "address");
        _ = Properties(root.GetProperty("paymentTerms")).Should().BeEquivalentTo("type");
        _ = root.GetProperty("paymentTerms").GetProperty("type").GetString().Should().Be("cash");
        _ = Properties(root.GetProperty("branch")).Should().BeEquivalentTo("name", "address", "establishmentCode");
        _ = Properties(root.GetProperty("lines")[0]).Should().BeEquivalentTo("code", "description", "unitCode", "quantity", "unitPrice", "taxType");
    }

    [Fact]
    public void Serialize_AnonymousReceipt_LeavesOutEveryNullProperty()
    {
        var request = new SunatInvoiceRequest
        {
            ExternalId = "sale-2",
            DocumentType = SunatDocumentTypes.Boleta,
            Series = "B001",
            Number = 1,
            IssueDate = new DateOnly(2026, 12, 4),
            Currency = "PEN",
            PricesIncludeIgv = true,
            Branch = new SunatBranch("Centro"),
            Lines = [Line with { Code = null }]
        };

        var text = SunatJson.Serialize(request);
        using var json = JsonDocument.Parse(text);

        _ = text.Should().NotContain("null");
        _ = Properties(json.RootElement).Should().NotContain(["customer", "paymentTerms", "issueTime"]);
        _ = Properties(json.RootElement.GetProperty("branch")).Should().BeEquivalentTo("name");
        _ = SunatJson.Serialize(request).Should().Be(text);
    }

    [Fact]
    public void Serialize_Note_UsesTheNamesOfTheApi()
    {
        var request = new SunatNoteRequest
        {
            ExternalId = "return-1",
            Series = "BC01",
            Number = 2,
            IssueDate = new DateOnly(2026, 12, 4),
            IssueTime = new TimeOnly(10, 0, 0),
            AffectedDocument = new SunatAffectedReference(SunatDocumentTypes.Boleta, "B001", 1),
            ReasonCode = "07",
            Reason = "Devolucion",
            PricesIncludeIgv = true,
            Lines = [Line]
        };

        using var json = JsonDocument.Parse(SunatJson.Serialize(request));

        _ = Properties(json.RootElement).Should().BeEquivalentTo(
            "externalId", "series", "number", "issueDate", "issueTime", "affectedDocument", "reasonCode", "reason", "pricesIncludeIgv", "lines");
        _ = Properties(json.RootElement.GetProperty("affectedDocument")).Should().BeEquivalentTo("documentType", "series", "number");
    }

    [Theory]
    [InlineData(AfectacionIgv.Gravado, "taxed")]
    [InlineData(AfectacionIgv.Exonerado, "exempt")]
    [InlineData(AfectacionIgv.Inafecto, "unaffected")]
    public void From_Affectation_ReturnsTheTaxTypeOfTheApi(AfectacionIgv affectation, string expected) =>
        SunatTaxTypes.From(affectation).Should().Be(expected);

    [Fact]
    public void Deserialize_DocumentAnswer_ReadsTotalsNotesErrorAndWarnings()
    {
        const string body = """
            {"id":"9f0c8a52-8e4e-4a53-9c0e-0d8f2f6a1b11","externalId":"sale-1","documentType":"03","series":"B001","number":1,
             "fullNumber":"B001-1","issueDate":"2026-12-04","currency":"PEN","status":"Accepted",
             "totals":{"taxableAmount":10,"exemptAmount":5,"unaffectedAmount":3,"freeAmount":0,"igvAmount":1.8,"totalAmount":19.8},
             "digestValue":"abc","qrContent":"qr",
             "sunat":{"responseCode":"0","description":"Aceptado","notes":["4252 - observed"]},
             "error":{"code":"A.B","message":"m"},
             "links":{"self":"s","xml":"x","cdr":null,"pdf":"p"},
             "warnings":[{"code":"Document.Branch.EstablishmentCode.Missing","message":"w"}]}
            """;

        var response = JsonSerializer.Deserialize<SunatDocumentResponse>(body, SunatJson.Options)!;

        _ = response.Status.Should().Be(SunatDocumentStatus.Accepted);
        _ = response.Totals.Should().Be(new SunatTotals(10m, 5m, 3m, 0m, 1.8m, 19.8m));
        _ = response.Sunat!.Notes.Should().ContainSingle();
        _ = response.Error!.Code.Should().Be("A.B");
        _ = response.Links!.Cdr.Should().BeNull();
        _ = response.Warnings.Should().ContainSingle().Which.Code.Should().Be("Document.Branch.EstablishmentCode.Missing");
    }
}
