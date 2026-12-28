using CsvHelper;

namespace Capitalead.Data;

[CsvRecord]
public partial record ProspectCsv(
    [property: CsvColumn("Civilité", Index = 1)] string? Civilite,
    [property: CsvColumn(Index = 0)] string? Name,
    [property: CsvColumn("Téléphone", Index = 2)] string? Phone,
    [property: CsvColumn(Index = 3)] string? Zipcode);
