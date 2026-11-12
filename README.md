# QiPaymentSdk

.NET SDK for the **QiCard Payment Gateway** ([developer docs](https://developers-gate.qi.iq/docs/getting-started/payment-gateway-intro)).

The SDK covers the gateway's full server-side REST API:

- Create payments and send the customer to the hosted payment page (`formUrl`)
- Get a payment's status, refund it (full or partial), or cancel it, by the gateway's `paymentId` or by your own `requestId`
- Card tokenization: save a card, charge a saved card (including recurring charges), block a token
- Basic Auth and/or RSA-SHA256 request signing (`X-Signature`)
- Webhook signature verification and parsing
- Typed errors carrying every documented gateway error code

---

## Contents

1. [Requirements](#requirements)
2. [Installation](#installation)
3. [Configuration](#configuration)
4. [Registering the service](#registering-the-service)
5. [How a payment works](#how-a-payment-works)
6. [Create a payment](#create-a-payment)
7. [Get payment status](#get-payment-status)
8. [Refund a payment](#refund-a-payment)
9. [Cancel a payment](#cancel-a-payment)
10. [Webhooks](#webhooks)
11. [Card tokenization](#card-tokenization)
12. [Mobile app payments](#mobile-app-payments)
13. [Error handling](#error-handling)
14. [Signature authentication](#signature-authentication)
15. [API reference](#api-reference)
16. [Sandbox testing](#sandbox-testing)
17. [Notes and limitations](#notes-and-limitations)

---

## Requirements

- .NET 9 or .NET 10
- From QiCard (your acquirer):
  - **Terminal ID** (`X-Terminal-Id`)
  - **Basic Auth username and password**, and/or a registered **RSA key pair** for signature auth
  - The **gateway's RSA public key**, if you want to verify webhooks (ask Payment Gateway support for it)
- A public **HTTPS** endpoint for webhooks, if you use them (plain HTTP is not accepted)

## Installation

```bash
dotnet add package QiPaymentSdk
```

Everything is in two namespaces:

```csharp
using QiPaymentSdk;          // service, options, exceptions, signing helper
using QiPaymentSdk.Models;   // requests, responses, constants
```

---

## Configuration

All settings live in `QiPaymentOptions`.

| Option | Type | Required | Default | Description |
|---|---|---|---|---|
| `TerminalId` | `string` | **Yes** | — | Merchant Terminal ID, sent as `X-Terminal-Id` on every request. |
| `BaseUrl` | `string` | No | Sandbox URL | API base URL **including `/api/v1`**. Use the production URL QiCard gives you for live traffic. |
| `Username` | `string?` | For Basic Auth | `null` | Basic Auth username. |
| `Password` | `string?` | For Basic Auth | `null` | Basic Auth password. |
| `PrivateKey` | `string?` | For signature auth | `null` | Your RSA-2048 private key, **base64-encoded DER** (PKCS#8 or PKCS#1). |
| `GatewayPublicKey` | `string?` | For webhook verification | `null` | QiCard's RSA public key, **base64-encoded DER** (SubjectPublicKeyInfo or PKCS#1). |
| `DefaultCurrency` | `string` | No | `"IQD"` | Used to format amounts in refund and cancel signatures. See [Signature authentication](#signature-authentication). |
| `Timeout` | `TimeSpan` | No | 30 seconds | HTTP timeout for gateway calls. |

Which headers are sent:

- If `Username` and `Password` are set, every request carries `Authorization: Basic …`.
- If `PrivateKey` is set, every request also carries `X-Signature`.
- You can set both.

`QiPaymentEnvironments.SandboxUrl` holds the sandbox address: `https://uat-sandbox-3ds-api.qi.iq/api/v1`.

### Key format

Keys must be **base64 strings of the DER-encoded key**. PEM is **not** accepted, whether raw or base64-encoded.

If you generated keys the way QiCard's docs describe:

```bash
openssl genpkey -out rsakey.pem -algorithm RSA -pkeyopt rsa_keygen_bits:2048
openssl rsa -in rsakey.pem -inform pem -out rsakey.der -outform der
openssl rsa -in rsakey.der -inform der -pubout -outform der -out rsapubkey.der
```

then the configuration values are:

```bash
base64 -i rsakey.der          # → PrivateKey
```

```bash
base64 -i gateway-public.der  # → GatewayPublicKey
```

If you only have a `.pem` file, convert it to DER first:

```bash
openssl rsa -in key.pem -outform der | base64          # private key
```

```bash
openssl rsa -pubin -in pub.pem -outform der | base64   # public key
```

An invalid key fails on the first call that needs it:

- Value isn't valid base64 → `FormatException`
- Valid base64, but not a DER RSA key → `CryptographicException`

---

## Registering the service

### From `appsettings.json` (recommended)

```json
{
  "QiPayment": {
    "BaseUrl": "https://uat-sandbox-3ds-api.qi.iq/api/v1",
    "TerminalId": "<terminal id>",
    "Username": "<basic auth username>",
    "Password": "<basic auth password>",
    "GatewayPublicKey": "<base64 DER of the gateway public key>"
  }
}
```

```csharp
builder.Services.AddQiPayment(builder.Configuration.GetSection("QiPayment"));
```

Keep `Password` and `PrivateKey` out of source control: use user-secrets, environment variables (`QiPayment__Password`), or a secrets vault.

### From code

```csharp
builder.Services.AddQiPayment(new QiPaymentOptions
{
    BaseUrl = QiPaymentEnvironments.SandboxUrl,
    TerminalId = "<terminal id>",
    Username = "<username>",
    Password = "<password>",
    GatewayPublicKey = "<base64 DER>",
    Timeout = TimeSpan.FromSeconds(20)
});
```

### Using it

`AddQiPayment` registers `IQiPaymentService` as a **singleton**. Inject it anywhere:

```csharp
public sealed class CheckoutService(IQiPaymentService qi)
{
    // qi.CreatePaymentAsync(...)
}
```

### Without dependency injection

```csharp
var services = new ServiceCollection()
    .AddQiPayment(new QiPaymentOptions { TerminalId = "...", Username = "...", Password = "..." })
    .BuildServiceProvider();

var qi = services.GetRequiredService<IQiPaymentService>();
```

The HTTP client is registered under the name `QiPaymentService.HttpClientName` (`"QiPayment"`). Use it to add handlers such as retries or logging:

```csharp
builder.Services.AddHttpClient(QiPaymentService.HttpClientName)
    .AddHttpMessageHandler<MyLoggingHandler>();
```

---

## How a payment works

1. **Create** the payment on your server (`CreatePaymentAsync`). Save the `PaymentId` and `RequestId` with your order.
2. **Redirect** the customer to `payment.FormUrl` (web), or open it with the Mobile SDK (app).
3. The customer pays. The gateway handles 3-D Secure.
4. The gateway **POSTs the result** to your `NotificationUrl` (the webhook), if you set one.
5. **Verify** the webhook, then **confirm** with `GetPaymentStatusAsync` before you deliver goods.
6. The customer is sent back to your `FinishPaymentUrl`, if you set one. This is only a UX redirect, **not proof of payment**.

> Never mark an order as paid just because the customer reached `FinishPaymentUrl`. Browsers close and networks drop. The verified webhook plus a status check is the source of truth.

Possible payment statuses (`PaymentStatus` enum):

| Constant | Value | Meaning |
|---|---|---|
| `PaymentStatus.Created` | `CREATED` | Payment created; the customer hasn't finished yet. |
| `PaymentStatus.Success` | `SUCCESS` | Paid. |
| `PaymentStatus.Failed` | `FAILED` | Declined or failed. |
| `PaymentStatus.AuthenticationFailed` | `AUTHENTICATION_FAILED` | 3-D Secure failed. |
| `PaymentStatus.Unknown` | anything else | A value this SDK version doesn't recognize. Check with `GetPaymentStatusAsync` or QiCard support. |

`payment.IsSuccess` is shorthand for `Status == PaymentStatus.Success`. Check `payment.Canceled` separately.

---

## Create a payment

```csharp
Task<Payment> CreatePaymentAsync(CreatePaymentRequest request, CancellationToken cancellationToken = default);
```

```csharp
var payment = await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Amount = 25_000m,
    Currency = "IQD",
    Locale = "en_US",
    FinishPaymentUrl = "https://shop.example/checkout/finish?order=1001",
    NotificationUrl = "https://shop.example/webhooks/qi",
    CustomerInfo = new CustomerInfo
    {
        FirstName = "Ali",
        LastName = "Hassan",
        Phone = "9647xxxxxxxxx",
        Email = "ali@example.com"
    },
    AdditionalInfo = new() { ["orderId"] = "1001" }
});

// Store these with the order
order.QiPaymentId = payment.PaymentId;
order.QiRequestId = payment.RequestId;

return Redirect(payment.FormUrl!);
```

### `CreatePaymentRequest` fields

| Property | Type | Required | Description |
|---|---|---|---|
| `RequestId` | `string?` | No | Unique ID for this request. **Leave it `null`** and the SDK generates a UUID v4. Never reuse one. |
| `Amount` | `decimal?` | Yes* | Total amount, including fees. *Must be `null` when `NonPaymentOperation = true`. |
| `Currency` | `string` | **Yes** | ISO 4217 code, e.g. `"IQD"`. |
| `FinishPaymentUrl` | `string?` | No | Where the customer is redirected after paying (max 1024 chars). |
| `NotificationUrl` | `string?` | No | Your public HTTPS webhook URL. Without it you get no webhook, so you must poll `GetPaymentStatusAsync`. |
| `Locale` | `string?` | No | Payment page language, e.g. `"en_US"`. Defaults to the terminal's setting. |
| `Fees` | `decimal?` | No | Merchant fees (two decimal places). |
| `CustomerInfo` | `CustomerInfo?` | No | Payer details (see below). |
| `BrowserInfo` | `Dictionary<string, object?>?` | No | Browser details. If you send it, the gateway rejects it unless its mandatory fields are present. |
| `AdditionalInfo` | `Dictionary<string, string>?` | No | Your own key/value data, returned on the payment. |
| `AppChannel` | `bool?` | No | `true` for payments made in a mobile app. See [Mobile app payments](#mobile-app-payments). |
| `WithoutAuthenticate` | `bool?` | No | `false` (default) keeps the 3-D Secure challenge on. |
| `NeedPaymentToken` | `bool?` | No | Ask the gateway to issue a card token. |
| `TokenType` | `TokenType?` | No | Requested token type (`TokenType.Auth`, `NonRecur`, `Unauth`). |
| `NonPaymentOperation` | `bool?` | No | Save the card without charging it. |
| `Recurrent` | `bool?` | No | Merchant-initiated recurring charge on a saved token. |
| `PaymentData` | `PaymentData?` | No | Payment method; use it to charge a saved token. |

Properties left `null` are **not sent** to the gateway.

> QiCard's docs list `FinishPaymentUrl` and `NotificationUrl` as required. The SDK lets you omit them, for example on a terminal that has default URLs configured. If the gateway rejects a request without them, it returns `ValidationError` (21).

### `CustomerInfo`

All optional: `FirstName`, `MiddleName`, `LastName`, `Phone`, `Email`, `AccountId`, `AccountNumber`, `Address`, `City`.

### Response: `Payment`

| Property | Type | Description |
|---|---|---|
| `PaymentId` | `string?` | The gateway's transaction ID. Use it for status, refund, and cancel. |
| `RequestId` | `string?` | The `RequestId` used to create the payment. |
| `Status` | `PaymentStatus?` | See [the status table](#how-a-payment-works). |
| `IsSuccess` | `bool` | `Status == PaymentStatus.Success`. |
| `Canceled` | `bool?` | Whether the payment has been cancelled. |
| `Amount` | `decimal?` | Payment amount. |
| `ConfirmedAmount` | `decimal?` | Confirmed amount (in webhooks). |
| `Currency` | `string?` | ISO 4217 code. |
| `PaymentType` | `PaymentType?` | e.g. `PaymentType.Card`. |
| `CreationDate` | `string?` | ISO 8601 timestamp, kept as the raw string. |
| `FormUrl` | `string?` | Hosted payment page. Redirect the customer here. |
| `WithoutAuthenticate` | `bool?` | Whether 3-D Secure was skipped. |
| `Cancels` | `IReadOnlyList<CancelOperation>?` | Cancel attempts: `RequestId`, `Created`, `Successfully`, `Amount`. |
| `Details` | `OperationDetails?` | Processing details (see below). |
| `PaymentToken` | `PaymentToken?` | The saved-card token, when one was requested and issued. |
| `AdditionalInfo` | `Dictionary<string, JsonElement>?` | The data you sent in `AdditionalInfo`. |

`OperationDetails`: `ResultCode`, `ResultDescription`, `Rrn`, `ExternalRrn`, `AuthId`, `AuthDate`, `MaskedPan` (e.g. `521372******8582`), `PaymentSystem` (e.g. `VISA`, `MASTER_CARD`), `CustomDetails`.

Reading `AdditionalInfo` back:

```csharp
var orderId = payment.AdditionalInfo?["orderId"].GetString();
```

---

## Get payment status

```csharp
Task<Payment> GetPaymentStatusAsync(string paymentId, CancellationToken cancellationToken = default);
Task<Payment> GetPaymentStatusByRequestIdAsync(string paymentRequestId, CancellationToken cancellationToken = default);
```

```csharp
var payment = await qi.GetPaymentStatusAsync(order.QiPaymentId);

// or, by the RequestId you used when creating the payment
var payment = await qi.GetPaymentStatusByRequestIdAsync(order.QiRequestId);

if (payment.IsSuccess && payment.Canceled != true)
{
    // safe to fulfil
}
```

The lookup by request ID is useful when a create call timed out and you never received the `PaymentId`.

---

## Refund a payment

Full or partial refunds. The total of all refunds can't exceed the payment amount.

```csharp
Task<RefundPaymentResponse> RefundPaymentAsync(string paymentId, RefundPaymentRequest request, CancellationToken cancellationToken = default);
Task<RefundPaymentResponse> RefundPaymentByRequestIdAsync(string paymentRequestId, RefundPaymentRequest request, CancellationToken cancellationToken = default);
```

```csharp
var refund = await qi.RefundPaymentAsync(order.QiPaymentId, new RefundPaymentRequest
{
    Amount = 5_000m,
    Message = "Customer returned one item"
});

if (refund.IsSuccess)
{
    order.RefundIds.Add(refund.RefundId!);
}
```

### `RefundPaymentRequest`

| Property | Type | Required | Description |
|---|---|---|---|
| `Amount` | `decimal` | **Yes** | Amount to refund. |
| `RequestId` | `string?` | No | Auto-generated when `null`. |
| `Message` | `string?` | No | Reason for the refund. |
| `ExtParams` | `Dictionary<string, object?>?` | No | Extra parameters, e.g. `phone`, `recipientBankId`, `processRefundAsOct`. |

### `RefundPaymentResponse`

`RefundId`, `RequestId`, `PaymentId`, `Amount`, `Status` (`PaymentStatus?`), `IsSuccess`, `Canceled`, `Currency`, `CreationDate`, `Message`, `Details` (`OperationDetails`), `AdditionalInfo`.

---

## Cancel a payment

A payment can be cancelled before processing starts, or after it completes but while it awaits confirmation. For a payment that is already settled, use a refund.

```csharp
Task<Payment> CancelPaymentAsync(string paymentId, CancelPaymentRequest? request = null, CancellationToken cancellationToken = default);
Task<Payment> CancelPaymentByRequestIdAsync(string paymentRequestId, CancelPaymentRequest? request = null, CancellationToken cancellationToken = default);
```

```csharp
var payment = await qi.CancelPaymentAsync(order.QiPaymentId);

if (payment.Canceled == true)
{
    order.MarkCancelled();
}
```

`CancelPaymentRequest` is optional:

| Property | Type | Description |
|---|---|---|
| `RequestId` | `string?` | Auto-generated when `null`. |
| `Amount` | `decimal?` | Optional amount to cancel. |

---

## Webhooks

When a payment's status changes, the gateway sends an HTTP `POST` to the `NotificationUrl` you gave when creating it. The request carries:

- **Body:** the full `Payment` object as JSON
- **Header `X-Signature`:** a base64 RSA-SHA256 signature made with QiCard's private key

**You must respond with `200 OK`.** Otherwise the gateway keeps resending the same notification. Write your handler so it's safe to run more than once for the same payment.

```csharp
bool VerifyWebhookSignature(string rawBody, string signature);
Payment ParseWebhook(string rawBody);
```

### ASP.NET Core minimal API

```csharp
app.MapPost("/webhooks/qi", async (HttpRequest request, IQiPaymentService qi, OrderService orders) =>
{
    // Read the body exactly as received. Don't model-bind it first.
    using var reader = new StreamReader(request.Body);
    var rawBody = await reader.ReadToEndAsync();
    var signature = request.Headers["X-Signature"].ToString();

    if (!qi.VerifyWebhookSignature(rawBody, signature))
        return Results.Unauthorized();

    var payment = qi.ParseWebhook(rawBody);

    // Recommended: confirm with the API before fulfilling
    var confirmed = await qi.GetPaymentStatusAsync(payment.PaymentId!);

    if (confirmed.IsSuccess && confirmed.Canceled != true)
        await orders.MarkPaidAsync(confirmed.PaymentId!);   // must be idempotent
    else
        await orders.MarkFailedAsync(confirmed.PaymentId!, confirmed.Status);

    return Results.Ok();
});
```

### MVC controller

```csharp
[ApiController]
[Route("webhooks/qi")]
public sealed class QiWebhookController(IQiPaymentService qi) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive()
    {
        using var reader = new StreamReader(Request.Body);
        var rawBody = await reader.ReadToEndAsync();

        if (!qi.VerifyWebhookSignature(rawBody, Request.Headers["X-Signature"].ToString()))
            return Unauthorized();

        var payment = qi.ParseWebhook(rawBody);
        // ... update your order ...
        return Ok();
    }
}
```

### Verification behavior

- Requires `GatewayPublicKey`. Without it, `VerifyWebhookSignature` throws `InvalidOperationException`.
- Returns `false` for a wrong signature, an empty or invalid signature, an empty body, or a body that isn't JSON. It never throws for these.
- The signed data is built from the body's `paymentId`, `amount`, `currency`, `creationDate`, and `status` fields, following QiCard's reference implementation.

Webhook URL requirements: publicly reachable, **HTTPS**, and not behind authentication that the gateway can't pass.

---

## Card tokenization

Tokenization saves a customer's card as a reusable token, so returning customers can pay in one step and you can charge subscriptions. Ask QiCard to **enable tokenization (and recurring payments, if you need them) on your terminal** first.

### Token types (`TokenType` enum)

| Constant | Value | Customer-initiated payments | Recurring (`Recurrent = true`) |
|---|---|---|---|
| `TokenType.Auth` | `AUTH` | Yes | Yes |
| `TokenType.NonRecur` | `NON_RECUR` | Yes | No |
| `TokenType.Unauth` | `UNAUTH` | Yes, but the customer must authenticate each time | No |

You may receive a **less capable** token than you asked for, depending on how the customer authenticated. Always check `PaymentToken.Type`.

### 1. Save a card

**While charging it**, add `NeedPaymentToken` to a normal payment:

```csharp
await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Amount = 25_000m,
    Currency = "IQD",
    NeedPaymentToken = true,
    TokenType = TokenType.Auth,
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});
```

**Without charging it** (processed as a 0 IQD operation; `Amount` must stay `null`):

```csharp
var save = await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Currency = "IQD",
    NonPaymentOperation = true,
    NeedPaymentToken = true,   // required with NonPaymentOperation
    TokenType = TokenType.Auth,
    FinishPaymentUrl = "https://shop.example/cards/saved",
    NotificationUrl = "https://shop.example/webhooks/qi"
});

return Redirect(save.FormUrl!);   // the customer enters the card on QiCard's page
```

### 2. Receive the token

The token arrives on the payment object, in the webhook and in `GetPaymentStatusAsync`:

```csharp
var payment = qi.ParseWebhook(rawBody);

if (payment.IsSuccess && payment.PaymentToken is { Blocked: not true } token)
{
    await cards.SaveAsync(customerId,
        token: token.Token!,
        type: token.Type,         // TokenType.Auth / NonRecur / Unauth
        validTo: token.ValidTo);  // e.g. "2032-01-31"
}
```

`PaymentToken` has `Token`, `Type` (`TokenType?`), `ValidTo`, and `Blocked`. Store the token value securely, linked to the customer.

### 3. Charge a saved card

```csharp
// Customer is present at checkout and picks a saved card
var payment = await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Amount = 10_000m,
    Currency = "IQD",
    PaymentData = PaymentData.FromToken(savedToken),
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});

// UNAUTH tokens (and sometimes others) still need the customer to authenticate
if (payment.Status == PaymentStatus.Created && payment.FormUrl is not null)
    return Redirect(payment.FormUrl);
```

```csharp
// Subscription renewal, customer not present. Requires an AUTH token.
await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Amount = 10_000m,
    Currency = "IQD",
    Recurrent = true,
    PaymentData = PaymentData.FromToken(savedAuthToken),
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});
```

| Scenario | `Recurrent` | Usable token types |
|---|---|---|
| Scheduled charge without the customer (subscriptions, monthly bills) | `true` | `AUTH` |
| Customer present, picks a saved card | `false` / `null` | `AUTH`, `NON_RECUR`, `UNAUTH` |

The result still arrives via webhook. Treat it the same as any other payment. Token payments can be refunded and cancelled normally.

### 4. Block a token

Block a token when the customer removes the card, closes their account, or you suspect compromise. **Blocking is permanent.** To use the card again, the customer must save it again, which issues a new token.

```csharp
Task BlockTokenAsync(string token, BlockTokenRequest? request = null, CancellationToken cancellationToken = default);
```

```csharp
await qi.BlockTokenAsync(savedToken);
await cards.DeleteAsync(customerId, savedToken);
```

Token-related errors: `TokenNotFound` (31), `TokenProcessNotAllowed` (32, e.g. a recurring charge on a non-`AUTH` token), `InvalidTokenType` (35).

---

## Mobile app payments

For payments shown inside a mobile app through QiCard's Mobile Payment SDK (Android, iOS, Flutter, React Native), create the payment **on your server** with `AppChannel = true`, then pass the result to the app:

```csharp
var payment = await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Amount = 15_000m,
    Currency = "IQD",
    AppChannel = true,
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});

return Ok(new { payment.PaymentId, payment.FormUrl });
```

Keep your credentials on the server; never ship them in the app. Webhooks and status checks work exactly as for web payments.

---

## Error handling

Any non-2xx response from the gateway throws `QiPaymentException`:

| Property | Type | Description |
|---|---|---|
| `StatusCode` | `HttpStatusCode` | HTTP status, e.g. `400`, `500`. |
| `Code` | `int?` | The gateway's numeric `error.code`. |
| `ErrorCode` | `QiErrorCode?` | `Code` as an enum value, or `null` if it's absent or undocumented. |
| `Description` | `string?` | The gateway's `error.description`. |
| `RawBody` | `string?` | The raw response body, for logging. |

```csharp
try
{
    await qi.RefundPaymentAsync(paymentId, new RefundPaymentRequest { Amount = 5_000m });
}
catch (QiPaymentException ex) when (ex.ErrorCode == QiErrorCode.RefundsNotAllowed)
{
    // tell the user refunds aren't possible for this payment
}
catch (QiPaymentException ex) when (ex.ErrorCode is QiErrorCode.InternalSystemError or QiErrorCode.ExternalSystemError)
{
    // transient on QiCard's side: retry later with a NEW RequestId
}
catch (QiPaymentException ex)
{
    logger.LogError("Qi error {Code} {Description}: {Body}", ex.Code, ex.Description, ex.RawBody);
    throw;
}
```

Other exceptions you may see:

- `HttpRequestException`: network failure
- `TaskCanceledException`: the request exceeded `Timeout`, or your cancellation token fired
- `ArgumentException`: an empty `paymentId`, request ID, or token was passed

### Error codes (`QiErrorCode`)

| Code | Enum | Meaning |
|---|---|---|
| 1 | `OrderAlreadyExists` | An order with this identifier already exists. |
| 2 | `OrderNotFound` | No order for this identifier. |
| 3 | `OrderAlreadyCancelled` | The order is already cancelled. |
| 4 | `NoCompatibleServicesFound` | No service compatible with the request. |
| 5 | `CanNotProcessRequest` | The request couldn't be processed. |
| 6 | `RequisitesNotFound` | Requested requisites don't exist. |
| 7 | `RequisitesAlreadyExists` | Requisites already exist. |
| 8 | `CanNotCreateNewRequisites` | New requisites couldn't be created. |
| 9 | `TerminalNotFound` | `TerminalId` not found. |
| 10 | `PaymentAlreadyExists` | A payment with this identifier already exists (reused `RequestId`). |
| 11 | `MaxNumberOfPaymentsForOrderExceeded` | Too many payments for this order. |
| 12 | `PaymentNotFound` | No payment for this ID. |
| 13 | `UnknownStrategy` | Unrecognized processing strategy. |
| 14 | `ProcessingImpossible` | The payment can't be processed in its current state. |
| 15 | `CanNotCancelPayment` | The payment can't be cancelled. |
| 16 | `CanNotConfirmPayment` | The payment can't be confirmed. |
| 17 | `CanNotFinishAuthentication` | 3-D Secure couldn't complete. |
| 18 | `RefundsNotAllowed` | Refunds aren't allowed for this payment. |
| 19 | `PaymentParamsNotFound` | Required payment parameters are missing. |
| 20 | `RefundError` | The refund failed. |
| 21 | `ValidationError` | One or more fields failed validation. |
| 22 | `IncorrectPaymentState` | Wrong payment state for this operation. |
| 23 | `InternalSystemError` | Unexpected gateway error. |
| 24 | `ExternalSystemError` | An external system returned an error. |
| 26 | `InvalidPaymentFormDomain` | Invalid payment form domain. |
| 27 | `BadCredentials` | Wrong username/password or signature. |
| 28 | `LimitViolation` | A configured limit was exceeded. |
| 29 | `TransferNotFound` | Transfer not found. |
| 30 | `IncorrectTransferState` | Wrong transfer state. |
| 31 | `TokenNotFound` | Token doesn't exist (check the terminal and environment). |
| 32 | `TokenProcessNotAllowed` | The token type doesn't allow this operation. |
| 33 | `CanNotCancelTransfer` | The transfer can't be cancelled. |
| 34 | `TransferAlreadyExists` | The transfer already exists. |
| 35 | `InvalidTokenType` | `TokenType` isn't `AUTH`, `NON_RECUR`, or `UNAUTH`. |

Code 25 is unused. Treat any unlisted code (`ErrorCode == null`) as unexpected and contact QiCard support.

---

## Signature authentication

Signature auth is an alternative or addition to Basic Auth. You register your RSA public key with QiCard, then set `PrivateKey`. The SDK signs every request and sends the signature in the `X-Signature` header (RSA-SHA256, PKCS#1 v1.5, base64).

```csharp
builder.Services.AddQiPayment(new QiPaymentOptions
{
    TerminalId = "<terminal id>",
    PrivateKey = "<base64 DER private key>"
    // Username/Password may also be set; then both headers are sent
});
```

The signed string is pipe-separated (`|`) values in a fixed order. Missing values become `-`, and amounts are formatted with the currency's decimals (IQD → 3, e.g. `10` → `10.000`):

| Operation | Signed fields |
|---|---|
| Create payment | `terminalId\|requestId\|amount\|currency\|withoutAuthenticate\|recurrent\|paymentToken` |
| Get status (both variants) | `terminalId\|requestId\|paymentId-or-requestId` |
| Refund / cancel (all variants) | `terminalId\|requestId\|amount\|paymentId-or-requestId` |

Refund and cancel requests don't carry a currency, so their amount uses `DefaultCurrency` (default `IQD`). Change it if your terminal uses another currency.

The `QiSignature` static class exposes these builders (`ForCreatePayment`, `ForStatus`, `ForAmountOperation`, `ForWebhook`) and `Sign` / `Verify`. Use them to debug a signature mismatch with QiCard support.

> See [Notes and limitations](#notes-and-limitations) for the parts of signature auth that QiCard's documentation leaves unclear. Basic Auth has none of these gaps.

---

## API reference

### `IQiPaymentService`

| Method | Gateway call | Returns |
|---|---|---|
| `CreatePaymentAsync(request)` | `POST /payment` | `Payment` |
| `GetPaymentStatusAsync(paymentId)` | `GET /payment/{paymentId}/status` | `Payment` |
| `GetPaymentStatusByRequestIdAsync(requestId)` | `GET /payment/status/by/request/{requestId}` | `Payment` |
| `RefundPaymentAsync(paymentId, request)` | `POST /payment/{paymentId}/refund` | `RefundPaymentResponse` |
| `RefundPaymentByRequestIdAsync(requestId, request)` | `POST /payment/refund/by/request/{requestId}` | `RefundPaymentResponse` |
| `CancelPaymentAsync(paymentId, request?)` | `POST /payment/{paymentId}/cancel` | `Payment` |
| `CancelPaymentByRequestIdAsync(requestId, request?)` | `POST /payment/cancel/by/request/{requestId}` | `Payment` |
| `BlockTokenAsync(token, request?)` | `POST /token/{token}/block` | — |
| `VerifyWebhookSignature(rawBody, signature)` | — (local) | `bool` |
| `ParseWebhook(rawBody)` | — (local) | `Payment` |

All async methods accept an optional `CancellationToken`.

### Models (`QiPaymentSdk.Models`)

| Kind | Records |
|---|---|
| Requests | `CreatePaymentRequest`, `RefundPaymentRequest`, `CancelPaymentRequest`, `BlockTokenRequest` |
| Responses | `Payment`, `RefundPaymentResponse` |
| Nested data | `CustomerInfo`, `PaymentData`, `PaymentToken`, `OperationDetails`, `CancelOperation` |

### Enums

| Enum | Members (gateway value) |
|---|---|
| `PaymentStatus` | `Created` (`CREATED`), `Success` (`SUCCESS`), `Failed` (`FAILED`), `AuthenticationFailed` (`AUTHENTICATION_FAILED`) |
| `TokenType` | `Auth` (`AUTH`), `NonRecur` (`NON_RECUR`), `Unauth` (`UNAUTH`) |
| `PaymentType` | `Card` (`CARD`), `PaymentToken` (`PAYMENT_TOKEN`) |
| `QiErrorCode` | See [Error codes](#error-codes-qierrorcode) |

Each of the first three enums also has an `Unknown` (0) member:

- **Reading:** a value from the gateway that the SDK doesn't recognize becomes `Unknown`, so a new status or payment type won't break your code. A field missing from the response is `null`.
- **Sending:** `Unknown` can't be sent. Setting it on a request throws a `JsonException`.

### Constants

| Class | Values |
|---|---|
| `QiPaymentEnvironments` | `SandboxUrl` |
| `QiPaymentService` | `HttpClientName` (`"QiPayment"`) |

### Helpers

- `PaymentData.FromToken(string token)` builds the `PaymentData` that charges a saved card.

### Conventions

- All models are immutable records with `init` properties. Use `with` to copy and modify one.
- Every `RequestId` is generated as a UUID v4 when you leave it `null`. If you set it yourself, it **must be unique** for every request, including retries.
- Amounts are `decimal`. Gateway dates are kept as the raw strings it sends.

---

## Sandbox testing

Use `QiPaymentEnvironments.SandboxUrl` as `BaseUrl`. QiCard publishes shared sandbox credentials (username, password, terminal ID), test card numbers, and a static 3-D Secure OTP on its [Sandbox Environment](https://developers-gate.qi.iq/docs/api-auth/sandbox-test) page. Sandbox data only works in the sandbox.

To receive webhooks locally, expose your app over HTTPS with a tunnel such as ngrok or Cloudflare Tunnel, and use that URL as `NotificationUrl`.

A quick end-to-end check:

```csharp
var created = await qi.CreatePaymentAsync(new CreatePaymentRequest
{
    Amount = 1_000m,
    Currency = "IQD",
    FinishPaymentUrl = "https://example.com/finish",
    NotificationUrl = "https://<your-tunnel>/webhooks/qi"
});

Console.WriteLine(created.FormUrl);   // open it, pay with the sandbox test card

var status = await qi.GetPaymentStatusAsync(created.PaymentId!);
Console.WriteLine(status.Status);     // SUCCESS after paying
```

---

## Notes and limitations

- **Signed status requests:** QiCard's docs include a `requestId` in the status signature but don't say where a `GET` request should carry it. The SDK sends it as a `?requestId=` query parameter. Confirm this with QiCard before relying on signature-only auth for status calls.
- **Create payment signature:** QiCard's docs list 7 signed fields, but their example string shows 8. The SDK follows the documented field list.
- **Block token signature:** not documented by QiCard. The SDK signs `terminalId|requestId|token`.
- **Production URL:** not published in QiCard's public docs. Get it from QiCard and set it as `BaseUrl`.
- **Rate limits:** the gateway doesn't currently enforce any, but QiCard may add limits later.

If signed calls fail with `BadCredentials` (27) while Basic Auth works, send QiCard the string returned by the matching `QiSignature.For…` method so they can compare it with what the gateway expects.
