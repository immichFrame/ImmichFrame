using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.WebApi.Models
{
    public class AssetDisplayedNotification : IWebhookNotification
    {
        public string Name { get; set; }
        public string ClientIdentifier { get; set; }
        public DateTime DateTime { get; set; }
        public Guid AssetId { get; set; }

        public AssetDisplayedNotification(Guid assetId, string clientIdentifier)
        {
            Name = nameof(AssetDisplayedNotification);
            ClientIdentifier = clientIdentifier;
            DateTime = DateTime.Now;
            AssetId = assetId;
        }
    }
}
