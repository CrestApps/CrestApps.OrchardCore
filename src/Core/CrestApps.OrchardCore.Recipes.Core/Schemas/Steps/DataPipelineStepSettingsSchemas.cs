using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Describes the settings of the data pipeline steps of Orchard Core, which a step holds in its <c>Properties</c> under
/// the name of their type. A 'Union' step has no settings.
/// </summary>
internal static class DataPipelineStepSettingsSchemas
{
    /// <summary>
    /// Builds the schemas of the settings of the built-in steps, by the name of their type.
    /// </summary>
    public static (string Name, JsonSchemaBuilder Schema)[] Build()
        =>
        [
            ("AggregateStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("GroupBy", RecipeStepSchemaBuilders.StringArray().Description("The fields whose values define the groups. When empty, every row belongs to one group.")),
                    ("Measures", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the field that holds the value.")),
                            ("Function", RecipeStepSchemaBuilders.String().Enum("None", "Count", "CountDistinct", "Sum", "Average", "Min", "Max", "Median").Default("Count").Description("The function to compute.")),
                            ("Field", RecipeStepSchemaBuilders.String().Description("The field the function reads. A count without a field counts the rows.")),
                        ])).Description("The values computed for each group.")),
                ])
                .Description("The settings of an 'Aggregate' step.")),
            ("CalculatedFieldsStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Fields", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the field.")),
                            ("Formula", RecipeStepSchemaBuilders.String().Description("The formula, for example '[Price] * [Quantity]'.")),
                        ])).Description("The fields to calculate, in order.")),
                ])
                .Description("The settings of a 'CalculatedFields' step.")),
            ("ConvertTimeZoneStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Fields", RecipeStepSchemaBuilders.StringArray().Description("The date and time fields to convert. When empty, every date and time field is converted.")),
                    ("Conversion", RecipeStepSchemaBuilders.String().Enum("FromUtc", "ToUtc").Default("FromUtc").Description("The direction of the conversion.")),
                    ("TimeZone", RecipeStepSchemaBuilders.String().Enum("Site", "User", "Specific").Default("Site").Description("The time zone of the values: the one of the site, of the user the pipeline runs for, or 'TimeZoneId'.")),
                    ("TimeZoneId", RecipeStepSchemaBuilders.String().Description("The IANA identifier of the time zone when 'TimeZone' is 'Specific', for example 'Europe/Paris'.")),
                ])
                .Description("The settings of a 'ConvertTimeZone' step.")),
            ("CreateFileStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Format", RecipeStepSchemaBuilders.String().Examples("csv", "json", "jsonl", "xlsx").Default("csv").Description("The technical name of the file format.")),
                    ("FileName", RecipeStepSchemaBuilders.String().Description("The name of the file, without its extension. It can use placeholders, for example 'orders-{Date:yyyyMMdd}'.")),
                    ("IncludeHeader", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether a CSV file or a workbook starts with a row of column names.")),
                    ("UseDisplayNames", RecipeStepSchemaBuilders.Boolean().Description("Whether the columns are named with the labels of the fields instead of their technical names.")),
                    ("Delimiter", RecipeStepSchemaBuilders.String().Default(",").Description("The character that separates the values of a CSV file.")),
                    ("SheetName", RecipeStepSchemaBuilders.String().Description("The name of the worksheet of a workbook. With several inputs, one name per line, in the order of the connections.")),
                    ("Indented", RecipeStepSchemaBuilders.Boolean().Description("Whether a JSON file is indented.")),
                ])
                .Description("The settings of a 'CreateFile' step.")),
            ("DataSourceStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Source", RecipeStepSchemaBuilders.String().Description("The technical name of the data source, for example 'Contents'.")),
                    ("DataSet", RecipeStepSchemaBuilders.String().Description("The technical name of the data set.")),
                    ("Fields", RecipeStepSchemaBuilders.StringArray().Description("The fields to read, in order. When empty, every field is read.")),
                    ("Filters", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Field", RecipeStepSchemaBuilders.String().Description("The field to compare.")),
                            ("Operator", RecipeStepSchemaBuilders.String().Enum("Equals", "NotEquals", "Contains", "NotContains", "StartsWith", "EndsWith", "GreaterThan", "GreaterThanOrEqual", "LessThan", "LessThanOrEqual", "Between", "In", "NotIn", "IsEmpty", "IsNotEmpty", "InLastDays", "InNextDays").Description("The comparison.")),
                            ("Values", RecipeStepSchemaBuilders.StringArray().Description("The values to compare with, as text: numbers with a dot, dates as 'yyyy-MM-dd'.")),
                        ])).Description("The conditions the rows must match.")),
                    ("MaxRows", RecipeStepSchemaBuilders.Integer().Description("The maximum number of rows to read. 0 reads every row.")),
                    ("IncrementalField", RecipeStepSchemaBuilders.String().Description("The field that makes the step read only the rows that are new or changed since the last successful run, for example a modification date. When empty, every run reads every row.")),
                    ("Parameters", RecipeStepSchemaBuilders.Object().AdditionalProperties(RecipeStepSchemaBuilders.String()).Description("The values of the parameters of a data set that takes them, such as a saved query.")),
                ])
                .Description("The settings of a 'DataSource' step.")),
            ("DistinctStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Fields", RecipeStepSchemaBuilders.StringArray().Description("The fields whose values identify a duplicate. When empty, every field is compared.")),
                ])
                .Description("The settings of a 'Distinct' step.")),
            ("FilterStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Condition", RecipeStepSchemaBuilders.String().Description("The condition the rows must match: a formula that is true or false.")),
                ])
                .Description("The settings of a 'Filter' step.")),
            ("JoinStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("JoinType", RecipeStepSchemaBuilders.String().Enum("Inner", "Left", "Right", "Full").Default("Inner").Description("Which rows without a match are kept.")),
                    ("Keys", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("LeftField", RecipeStepSchemaBuilders.String().Description("The field of the left input.")),
                            ("RightField", RecipeStepSchemaBuilders.String().Description("The field of the right input.")),
                        ])).Description("The pairs of fields whose values must be equal for two rows to match.")),
                    ("IgnoreCase", RecipeStepSchemaBuilders.Boolean().Description("Whether text keys match ignoring case.")),
                    ("RightPrefix", RecipeStepSchemaBuilders.String().Default("Right.").Description("The prefix added to a field of the right input whose name the left input already has.")),
                ])
                .Description("The settings of a 'Join' step.")),
            ("LimitStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Count", RecipeStepSchemaBuilders.Integer().Default(100).Description("The number of rows to keep.")),
                    ("Skip", RecipeStepSchemaBuilders.Integer().Description("The number of rows to skip first.")),
                ])
                .Description("The settings of a 'Limit' step.")),
            ("ReadMediaFileStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Path", RecipeStepSchemaBuilders.String().Description("The path of the file in the media library.")),
                    ("Format", RecipeStepSchemaBuilders.String().Description("The technical name of the format of the file. When omitted, it comes from the extension.")),
                    ("Delimiter", RecipeStepSchemaBuilders.String().Default(",").Description("The character that separates the values of a CSV file.")),
                    ("HasHeaderRow", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the first row of a CSV file or a workbook holds the names of the columns.")),
                    ("SheetName", RecipeStepSchemaBuilders.String().Description("The worksheet of a workbook to read. When omitted, the first one.")),
                ])
                .Description("The settings of a 'ReadMediaFile' step.")),
            ("SaveContentItemsStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("ContentType", RecipeStepSchemaBuilders.String().Description("The content type of the items.")),
                    ("Mode", RecipeStepSchemaBuilders.String().Enum("CreateOrUpdate", "CreateOnly", "UpdateOnly").Default("CreateOrUpdate").Description("Whether rows create items, update them, or both.")),
                    ("MatchBy", RecipeStepSchemaBuilders.String().Enum("ContentItemId", "DisplayText").Default("ContentItemId").Description("How a row finds the item it updates.")),
                    ("KeyField", RecipeStepSchemaBuilders.String().Description("The field of the rows that holds the value of 'MatchBy'.")),
                    ("Mappings", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Target", RecipeStepSchemaBuilders.String().Description("The column of the content type to write, for example 'TitlePart.Title' or 'Product.Price'.")),
                            ("Source", RecipeStepSchemaBuilders.String().Description("The field of the rows that holds the value.")),
                        ])).Description("The fields of the rows written to the parts and fields of the items.")),
                    ("Publish", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the items are published instead of saved as drafts.")),
                    ("BatchSize", RecipeStepSchemaBuilders.Integer().Default(100).Description("The number of items saved to the database at once.")),
                ])
                .Description("The settings of a 'SaveContentItems' step.")),
            ("SaveToMediaStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Folder", RecipeStepSchemaBuilders.String().Description("The folder of the media library the files are saved to. Empty for the root.")),
                    ("Overwrite", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether a file with the same name is replaced. Otherwise a number is added to the name.")),
                ])
                .Description("The settings of a 'SaveToMedia' step.")),
            ("SelectFieldsStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Fields", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Field", RecipeStepSchemaBuilders.String().Description("The name of the input field.")),
                            ("Name", RecipeStepSchemaBuilders.String().Description("The new name of the field. Omit it to keep the name.")),
                            ("Type", RecipeStepSchemaBuilders.String().Enum("Text", "Integer", "Decimal", "Boolean", "Date", "DateTime").Description("The type to convert the values to. Omit it to keep their type.")),
                        ])).Description("The fields to keep, in order. When empty, every field is kept.")),
                ])
                .Description("The settings of a 'SelectFields' step.")),
            ("SendByEmailStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("To", RecipeStepSchemaBuilders.String().Description("The recipients, separated by commas or semicolons.")),
                    ("Cc", RecipeStepSchemaBuilders.String().Description("The recipients of a copy, separated by commas or semicolons.")),
                    ("Bcc", RecipeStepSchemaBuilders.String().Description("The recipients of a blind copy, separated by commas or semicolons.")),
                    ("Subject", RecipeStepSchemaBuilders.String().Description("The subject. It can use placeholders, for example '{PipelineName} - {Date:yyyy-MM-dd}'.")),
                    ("Body", RecipeStepSchemaBuilders.String().Description("The body. It can use placeholders, for example '{FileNames}'.")),
                    ("IsHtmlBody", RecipeStepSchemaBuilders.Boolean().Description("Whether the body is HTML.")),
                    ("MaxAttachmentSizeMegabytes", RecipeStepSchemaBuilders.Integer().Default(10).Description("The maximum total size of the attachments, in megabytes. The step fails when the files are larger.")),
                    ("SendWhenEmpty", RecipeStepSchemaBuilders.Boolean().Description("Whether an email is sent when there are no files to attach.")),
                ])
                .Description("The settings of a 'SendByEmail' step.")),
            ("SendToWebApiStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Url", RecipeStepSchemaBuilders.String().Description("The absolute http or https URL the files are sent to.")),
                    ("Method", RecipeStepSchemaBuilders.String().Enum("Post", "Put").Default("Post").Description("The HTTP method of the requests.")),
                    ("BodyMode", RecipeStepSchemaBuilders.String().Enum("Multipart", "Raw").Default("Multipart").Description("Whether each file is sent in a multipart form or as the body itself.")),
                    ("FormFieldName", RecipeStepSchemaBuilders.String().Default("file").Description("The name of the form field that holds the file in a multipart form.")),
                    ("Headers", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Name", RecipeStepSchemaBuilders.String().Description("The name of the header.")),
                            ("Value", RecipeStepSchemaBuilders.String().Description("The value of the header.")),
                        ])).Description("The headers added to each request. They are not secret: set credentials with 'Authentication'.")),
                    ("Authentication", RecipeStepSchemaBuilders.String().Enum("None", "Basic", "Bearer", "ApiKey").Default("None").Description("How the requests are authenticated.")),
                    ("Username", RecipeStepSchemaBuilders.String().Description("The user name of the basic authentication.")),
                    ("ProtectedPassword", RecipeStepSchemaBuilders.String().Description("The password of the basic authentication. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("ProtectedToken", RecipeStepSchemaBuilders.String().Description("The bearer token. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("ApiKeyHeaderName", RecipeStepSchemaBuilders.String().Default("X-API-Key").Description("The name of the header that holds the API key.")),
                    ("ProtectedApiKey", RecipeStepSchemaBuilders.String().Description("The API key. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("TimeoutSeconds", RecipeStepSchemaBuilders.Integer().Default(100).Description("The number of seconds to wait for the answer to each request.")),
                ])
                .Description("The settings of a 'SendToWebApi' step.")),
            ("ShareDownloadLinkStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Recipients", RecipeStepSchemaBuilders.StringArray().Description("The user names or emails of the users the files are shared with.")),
                    ("ExpiresAfterDays", RecipeStepSchemaBuilders.Integer().Default(7).Description("The number of days a link works.")),
                    ("MaxDownloads", RecipeStepSchemaBuilders.Integer().Description("How many times each link can be used. 0 for no limit.")),
                    ("Subject", RecipeStepSchemaBuilders.String().Description("The subject of the email. It can use placeholders.")),
                    ("Message", RecipeStepSchemaBuilders.String().Description("A message added to the email.")),
                ])
                .Description("The settings of a 'ShareDownloadLink' step.")),
            ("SortStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Keys", RecipeStepSchemaBuilders.Array(RecipeStepSchemaBuilders.Object(
                        [
                            ("Field", RecipeStepSchemaBuilders.String().Description("The field to sort by.")),
                            ("Descending", RecipeStepSchemaBuilders.Boolean().Description("Whether the largest values come first.")),
                        ])).Description("The fields to sort by, in order.")),
                ])
                .Description("The settings of a 'Sort' step.")),
            ("UploadToFtpStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Host", RecipeStepSchemaBuilders.String().Description("The host name or IP address of the server.")),
                    ("Port", RecipeStepSchemaBuilders.Integer().Default(21).Description("The port of the server.")),
                    ("Encryption", RecipeStepSchemaBuilders.String().Enum("ExplicitTls", "ImplicitTls", "None").Default("ExplicitTls").Description("How the connection is encrypted.")),
                    ("ValidateCertificate", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether the certificate of the server must be valid.")),
                    ("Username", RecipeStepSchemaBuilders.String().Description("The user name.")),
                    ("ProtectedPassword", RecipeStepSchemaBuilders.String().Description("The password. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("RemoteFolder", RecipeStepSchemaBuilders.String().Description("The folder the files are uploaded to. It can use placeholders, and is created when it does not exist.")),
                    ("Overwrite", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether existing files are replaced. Otherwise the step fails when a file exists.")),
                    ("TimeoutSeconds", RecipeStepSchemaBuilders.Integer().Default(30).Description("The number of seconds to wait for the server.")),
                ])
                .Description("The settings of an 'UploadToFtp' step.")),
            ("UploadToSftpStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("Host", RecipeStepSchemaBuilders.String().Description("The host name or IP address of the server.")),
                    ("Port", RecipeStepSchemaBuilders.Integer().Default(22).Description("The port of the server.")),
                    ("Username", RecipeStepSchemaBuilders.String().Description("The user name.")),
                    ("ProtectedPassword", RecipeStepSchemaBuilders.String().Description("The password. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("ProtectedPrivateKey", RecipeStepSchemaBuilders.String().Description("The private key, in PEM or OpenSSH format. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("ProtectedPassphrase", RecipeStepSchemaBuilders.String().Description("The passphrase of the private key. Protected with the keys of the site, so a clear value does not work: enter it in the designer before publishing.")),
                    ("HostKeyFingerprint", RecipeStepSchemaBuilders.String().Description("The expected SHA-256 fingerprint of the host key, for example 'SHA256:...'. When it is empty, the host is not verified.")),
                    ("RemoteFolder", RecipeStepSchemaBuilders.String().Description("The folder the files are uploaded to. It can use placeholders, and is created when it does not exist.")),
                    ("Overwrite", RecipeStepSchemaBuilders.Boolean().Default(true).Description("Whether existing files are replaced. Otherwise the step fails when a file exists.")),
                    ("TimeoutSeconds", RecipeStepSchemaBuilders.Integer().Default(30).Description("The number of seconds to wait for the server.")),
                ])
                .Description("The settings of an 'UploadToSftp' step.")),
            ("ZipFilesStepSettings", RecipeStepSchemaBuilders.Object(
                [
                    ("FileName", RecipeStepSchemaBuilders.String().Description("The name of the archive, without its extension. It can use placeholders.")),
                ])
                .Description("The settings of a 'ZipFiles' step.")),
        ];
}
