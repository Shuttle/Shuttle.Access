using Shuttle.Contract;

namespace Shuttle.Access.Query;

public class TenantAccessScope
{
    public string Name { get; set; } = string.Empty;
    public string Application { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsWriteAvailable { get; set; }

    public class Specification
    {
        private readonly List<string> _names = [];

        public IEnumerable<string> Names => _names.AsReadOnly();
        public string Application { get; private set; } = string.Empty;
        public Guid? IdentityId { get; private set; }

        public Specification AddNames(IEnumerable<string> names)
        {
            _names.AddRange(Guard.AgainstNull(names).Except(_names));

            return this;
        }

        public Specification WithApplication(string application)
        {
            Application = Guard.AgainstEmpty(application);

            return this;
        }

        /// <summary>
        ///     Only the scopes that were registered by the given identity of an application.
        /// </summary>
        public Specification WithIdentityId(Guid identityId)
        {
            IdentityId = identityId;

            return this;
        }
    }
}
