namespace FFM.Workforce.Domain.Entities
{
    public class CancellationReasonLookup
    {
        public int Id { get; private set; }
        public string ReasonCode { get; private set; } = string.Empty;
        public string Label { get; private set; } = string.Empty;

        private CancellationReasonLookup() { }

        public CancellationReasonLookup(int id, string reasonCode, string label)
        {
            Id = id;
            ReasonCode = reasonCode;
            Label = label;
        }
    }
}
