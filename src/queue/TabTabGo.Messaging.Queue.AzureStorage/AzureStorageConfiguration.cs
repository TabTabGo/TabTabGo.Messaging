namespace TabTabGo.Messaging.Queue.AzureStorage
{
    /// <summary>Azure Storage queue options.</summary>
    public class AzureStorageConfiguration
    {
        /// <summary>The storage connection string (from your secret store).</summary>
        public string? ConnectionString { get; set; }
    }
}