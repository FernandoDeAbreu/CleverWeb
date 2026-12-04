namespace CleverWeb.Infrastructure.Tenant
{
    public class TenantAccessor : ITenantAccessor
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public TenantAccessor(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public int? CurrentTenantId
        {
            get
            {
                var context = _httpContextAccessor.HttpContext;
                var claim = context?.User?.FindFirst("tenant_id");

                if (context?.User.Identity?.IsAuthenticated != true || claim == null
                    || !int.TryParse(claim.Value, out var tenantId) || tenantId <= 0)
                    return null;

                return tenantId;
            }
        }

        public bool IsGlobalAdmin => CurrentTenantId.HasValue
            && _httpContextAccessor.HttpContext?.User.HasClaim("is_global_admin", "true") == true;
    }
}
