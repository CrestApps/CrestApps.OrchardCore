namespace CrestApps.OrchardCore.Subscriptions.Core;

/// <summary>
/// Defines shared constants used by the subscriptions module.
/// </summary>
public static class SubscriptionConstants
{
    /// <summary>
    /// The request groups of Orchard Core's Rate Limits that Subscriptions tags its routes with.
    /// </summary>
    public static class RateLimitGroups
    {
        /// <summary>
        /// Beginning an installment plan's down payment and polling its status: 60 a minute per user.
        /// </summary>
        public const string InstallmentPayment = "installment-payment";

        /// <summary>
        /// Opening a subscription's card page and changing the card: 20 a minute per client.
        /// </summary>
        public const string SubscriptionCard = "subscription-card";

        /// <summary>
        /// Accepting the terms of a site: 20 a minute per client.
        /// </summary>
        public const string SiteTerms = "site-terms";

        /// <summary>
        /// Working out and making a change of plan: 20 a minute per client.
        /// </summary>
        public const string SubscriptionPlanChange = "subscription-plan-change";
    }

    /// <summary>
    /// The content type stereotype used to identify subscription content types.
    /// </summary>
    public const string Stereotype = "Subscription";

    /// <summary>
    /// The YesSql collection the durable subscription agreements are stored in. Keeping them in their own
    /// collection means a subscription report never scans the tenant's whole document table.
    /// </summary>
    public const string SubscriptionCollectionName = "Subscription";

    /// <summary>
    /// The record kind of a subscription agreement: what a record reference to a subscription names. It is stored in
    /// every reference, so it never changes.
    /// </summary>
    public const string RecordKind = "Subscription";

    /// <summary>
    /// The display type of an agreement's page in the administration, where a feature adds a section with a display driver of
    /// <c>SubscriptionAgreement</c> in the <c>Content</c> zone.
    /// </summary>
    public const string AgreementDetailDisplayType = "DetailAdmin";

    /// <summary>
    /// The display type of an agreement on a page its subscriber reads, such as the page where they change its card. A
    /// feature adds what belongs there with a display driver of <c>SubscriptionAgreement</c> in the <c>Content</c> zone.
    /// </summary>
    public const string AgreementCustomerDisplayType = "Customer";

    /// <summary>
    /// The YesSql collection the durable tenant provisioning jobs are stored in.
    /// </summary>
    public const string TenantProvisioningCollectionName = "TenantProvisioning";

    /// <summary>
    /// The YesSql collection installment plans are stored in.
    /// </summary>
    public const string InstallmentPlanCollectionName = "InstallmentPlan";

    /// <summary>
    /// Values shared by the installment plans feature.
    /// </summary>
    public static class InstallmentPlans
    {
        /// <summary>
        /// The reference type on the ledger transactions that record a plan's payments; the reference id is the
        /// plan's identifier.
        /// </summary>
        public const string ReferenceType = "InstallmentPlan";

        /// <summary>
        /// The source on the ledger transactions that record a plan's payments.
        /// </summary>
        public const string TransactionSource = "installment-plan";

        /// <summary>
        /// The site settings group of the installment plan settings.
        /// </summary>
        public const string SettingsGroupId = "installment-plans";

        /// <summary>
        /// The prefix of the distributed lock taken while a plan is changed.
        /// </summary>
        public const string LockPrefix = "INSTALLMENT_PLAN_";

        /// <summary>
        /// The route name of the endpoint that starts a plan's down payment, at
        /// <c>{AdminUrlPrefix}/installment-plans/BeginPayment/{itemId}</c>.
        /// </summary>
        public const string BeginPaymentRouteName = "InstallmentPlansBeginPayment";

        /// <summary>
        /// The route name of the endpoint that reports whether a plan's down payment settled, at
        /// <c>{AdminUrlPrefix}/installment-plans/PaymentStatus/{itemId}</c>.
        /// </summary>
        public const string PaymentStatusRouteName = "InstallmentPlansPaymentStatus";

        /// <summary>
        /// The key of the "Choose how to pay" step a checkout that pays an outstanding transaction shows when the
        /// customer may pay it in installments.
        /// </summary>
        public const string CheckoutStepKey = "ChooseHowToPay";

        /// <summary>
        /// The option the "Choose how to pay" step posts for paying the balance in full. No installment option may use it.
        /// </summary>
        public const string PayInFullOptionId = "full";
    }

    /// <summary>
    /// The entitlement kinds shipped with the module. A kind selects the feature that applies what a
    /// subscription grants, so the subscription module never has to know what a role or a tenant is.
    /// </summary>
    public static class EntitlementKinds
    {
        /// <summary>
        /// Grants an Orchard Core role for as long as the subscription is current. Roles already gate
        /// content, features, and permissions, so this makes all of those subscription-aware at once.
        /// </summary>
        public const string Role = "Role";

        /// <summary>
        /// Grants access to a provisioned Orchard Core tenant for as long as the subscription is current.
        /// </summary>
        public const string Tenant = "Tenant";
    }

    /// <summary>
    /// Keys of a subscription entitlement's data.
    /// </summary>
    public static class EntitlementData
    {
        /// <summary>
        /// The provisioning job that created the tenant a tenant entitlement names. The entitlement acts only on a tenant
        /// that job created, so it can never suspend another customer's site that happens to have the same name.
        /// </summary>
        public const string ProvisioningJobId = "ProvisioningJobId";

        /// <summary>
        /// The Orchard Core tenant id of the site a tenant entitlement names. A site removed and then sold again under the
        /// same name is a new tenant with a new id, so the old subscription can't reach it.
        /// </summary>
        public const string TenantId = "TenantId";
    }

    /// <summary>
    /// The shell setting the Sites feature sets on a sold tenant it disabled because its subscription stopped being
    /// current, so a payment brings back only a site billing took down, never one an operator disabled. It holds the
    /// version the tenant's settings got with that change. Orchard Core gives them a new version on every change, so the
    /// mark counts only while the two are equal.
    /// </summary>
    public const string SuspendedBySubscriptionSetting = "SuspendedBySubscription";

    /// <summary>
    /// The shell setting that names the provisioning job which saved a sold tenant. A failed setup leaves the tenant
    /// behind uninitialized, and only a retry of the same job may take it over: another buyer's job for the same name would
    /// otherwise inherit its tenant id.
    /// </summary>
    public const string ProvisioningJobSetting = "SubscriptionProvisioningJobId";

    /// <summary>
    /// The shell setting that names the provisioning job whose own setup finished a sold tenant. A retry of that job
    /// records the site as created when an earlier attempt could not. <see cref="ProvisioningJobSetting"/> doesn't prove it:
    /// a person who finishes the leftover of a failed setup in the setup wizard keeps that one.
    /// </summary>
    public const string SetUpByJobSetting = "SubscriptionSetUpByJobId";

    /// <summary>
    /// The source of the expiry of a canceled subscription, or of a fixed term that billed every cycle, whose paid period
    /// ended long before the sweep found it: the backlog recorded before the sweep looked for them. It is expired without
    /// its workflow event.
    /// </summary>
    public const string LapsedBacklogSource = "lapsed-backlog";

    /// <summary>
    /// The content type name for the subscription summary dashboard widget.
    /// </summary>
    public const string SubscriptionSummaryWidgetType = "SubscriptionSummaryWidget";



    /// <summary>
    /// The prefix used to identify initial-fee payment entries.
    /// </summary>
    public const string InitialFeeIdPrefix = "__InitialFee";

    /// <summary>
    /// Defines named routes used by subscription payment and checkout endpoints.
    /// </summary>
    public static class RouteName
    {
        /// <summary>
        /// The route that starts a checkout for a published subscription plan.
        /// </summary>
        public const string Signup = "SubscriptionSignup";
    }

    /// <summary>
    /// Defines feature identifiers for subscription module features.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Orchard Core area name for the subscriptions module.
        /// </summary>
        public const string Area = "CrestApps.OrchardCore.Subscriptions";



        /// <summary>
        /// The feature identifier for selling Orchard Core tenants through the public checkout.
        /// </summary>
        public const string Tenants = "CrestApps.OrchardCore.Subscriptions.Tenants";

        /// <summary>
        /// The feature identifier for payment plans an administrator sets up for a customer.
        /// </summary>
        public const string Installments = "CrestApps.OrchardCore.Subscriptions.Installments";

        /// <summary>
        /// The identifier of the feature that has the buyers of a site accept the store's terms.
        /// </summary>
        public const string SiteTerms = "CrestApps.OrchardCore.Subscriptions.SiteTerms";
    }

    /// <summary>
    /// Defines keys for built-in subscription checkout flow steps.
    /// </summary>
    public static class StepKey
    {
        /// <summary>
        /// The step key for user registration.
        /// </summary>
        public const string UserRegistration = "UserRegistration";


        /// <summary>
        /// The checkout step key used to capture the details of a site bought through the public checkout.
        /// </summary>
        public const string TenantProvisioning = "TenantProvisioning";

        /// <summary>
        /// Where a checkout keeps the terms its buyer accepted. It is saved with the steps, so it is exported and erased
        /// with them, and is no step of its own.
        /// </summary>
        public const string SiteTerms = "SiteTerms";

    }

    /// <summary>
    /// Defines the data-protection purposes used by the subscription flow. A purpose is shared between the
    /// component that protects a secret and the component that consumes it, so it lives here rather than on
    /// either side: protecting with one purpose and unprotecting with another silently fails.
    /// </summary>
    public static class ProtectorPurposes
    {
        /// <summary>
        /// The purpose used to protect the tenant administrator password collected by the tenant onboarding
        /// step and consumed by the tenant provisioning handler.
        /// </summary>
        public const string TenantOnboardingStep = "TenantOnboardingStep";

        /// <summary>
        /// The data-protection purpose used for the password captured on the account step.
        /// </summary>
        public const string UserRegistrationStep = "UserRegistrationStep";

        /// <summary>
        /// The data-protection purpose used for the database connection string sold sites are created with.
        /// </summary>
        public const string OnboardingConnectionString = "SubscriptionOnboardingConnectionString";
    }
}
