using System.Security.Claims;

namespace CustomerDebtAPI.Services
{
    // The store of the logged-in user, read from the "store_id" claim in the login token.
    // The Superadmin has no store, so StoreId is null for them.
    public interface ICurrentStore
    {
        int? StoreId { get; }
    }

    public class CurrentStore : ICurrentStore
    {
        private readonly IHttpContextAccessor _accessor;

        public CurrentStore(IHttpContextAccessor accessor)
        {
            _accessor = accessor;
        }

        public int? StoreId
        {
            get
            {
                var value = _accessor.HttpContext?.User.FindFirstValue("store_id");
                return int.TryParse(value, out var id) ? id : null;
            }
        }
    }
}
