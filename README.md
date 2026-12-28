# QiPaymentSdk

.NET SDK for the **QiCard Payment Gateway**. Targets .NET 9 and .NET 10.

This guide is a complete reference: it explains how the gateway works, what every request and response field means, and how to do each step with the SDK. You don't need the SDK's source code or QiCard's website to follow it, though links to QiCard's [developer documentation](https://developers-gate.qi.iq/docs/getting-started/payment-gateway-intro) (v2.0.4) are given where useful.

---

## Contents

**Getting started**

1. [Introduction](#1-introduction)
2. [Key concepts and terminology](#2-key-concepts-and-terminology)
3. [How a payment flows](#3-how-a-payment-flows)
4. [Requirements](#4-requirements)
5. [Installation](#5-installation)
6. [Integration requirements](#6-integration-requirements)

**Setup**

7. [Configuration](#7-configuration)
8. [Registering the service](#8-registering-the-service)
9. [Authentication](#9-authentication)

**API**

10. [Payment object and statuses](#10-payment-object-and-statuses)
11. [Create Payment](#11-create-payment)
12. [Get Payment Status](#12-get-payment-status)
13. [Refund Payment](#13-refund-payment)
14. [Cancel Payment](#14-cancel-payment)
15. [Webhook notifications](#15-webhook-notifications)
16. [Payment tokenization (saved cards)](#16-payment-tokenization-saved-cards)
17. [Mobile app payments and Pay with SuperQi](#17-mobile-app-payments-and-pay-with-superqi)
18. [Error handling and error codes](#18-error-handling-and-error-codes)

**Operating**

19. [Sandbox environment and testing](#19-sandbox-environment-and-testing)
20. [Usage guidelines and rate limits](#20-usage-guidelines-and-rate-limits)
21. [Going live checklist](#21-going-live-checklist)
22. [Troubleshooting](#22-troubleshooting)

**Reference**

23. [SDK API reference](#23-sdk-api-reference)
24. [Notes and limitations](#24-notes-and-limitations)

---

# Getting started

## 1. Introduction

The QiCard Payment Gateway is a PCI-DSS–compliant platform for accepting digital payments in Iraq: card payments, saved-card tokens, and the Pay with SuperQi wallet, on the web and inside mobile apps.

The gateway sits between three parties: **your application**, the **card schemes / SuperQi wallet**, and the **acquiring bank**. Your servers never handle raw card numbers. Card data is entered on surfaces QiCard hosts (a hosted payment page, or the screens of QiCard's mobile SDK), and the gateway takes care of the sensitive steps:

| Step | Handled by the gateway |
|---|---|
| Card data capture | On the hosted payment page or in the mobile SDK, so card numbers never reach your servers. This greatly reduces your PCI compliance scope. |
| Cardholder authentication | 3-D Secure, which reduces fraud and shifts liability for authenticated payments. |
| Authorization and processing | Talking to the card schemes and the acquirer to authorize and settle the payment. |
| Notifications | Signed webhooks to your backend on every meaningful status change. |
| Lifecycle | Querying, refunding and cancelling payments through the API. |

QiCard exposes the same payment engine through two integration surfaces:

1. **The REST API**, used by your backend to create and manage payments. This SDK wraps the REST API completely. It's ideal for web checkouts (redirect the customer to the hosted page), headless commerce, reconciliation, and back-office work such as refunds.
2. **The Mobile Payment SDK** (Android, iOS, Flutter, React Native), which shows the payment screens inside your app. Your backend still creates the payment through the REST API (this SDK), then hands it to the app. See [section 17](#17-mobile-app-payments-and-pay-with-superqi).

Merchants using a CMS can also use QiCard's ready-made WordPress plugin instead of writing code.

### What this SDK does for you

- Sends the right headers (`X-Terminal-Id`, `Authorization`, `X-Signature`) on every call
- Generates a unique UUID `requestId` for every request you don't give one
- Builds and RSA-signs the signature string for signature-based authentication
- Verifies the RSA signature on webhooks
- Maps every field to typed C# records and enums
- Turns gateway errors into a typed `QiPaymentException` with the documented error code

---

## 2. Key concepts and terminology

| Term | Meaning |
|---|---|
| **Merchant Terminal** | The payment configuration your acquirer provisions for you. It decides which payment methods and permissions (for example tokenization, recurring payments) are enabled. |
| **Terminal ID** (`X-Terminal-Id`) | The identifier of your Merchant Terminal. Sent as a header on every API request. Set it as `TerminalId` in the SDK options. |
| **Payment object** | The record the gateway creates for each transaction. Carries `paymentId`, `formUrl`, `status` and related data. In the SDK, it's the `PaymentDetails` record. |
| **`paymentId`** | The gateway's reference for a transaction. Use it to query, refund or cancel. |
| **`requestId`** | A unique ID **you** generate for **every** request. The `requestId` of the create call also identifies the payment from your side, and can be used instead of `paymentId` to look the payment up. |
| **`formUrl`** | The secure link to the hosted payment page, returned when you create a payment. |
| **`notificationUrl`** | Your webhook endpoint. The gateway POSTs payment results to it. |
| **`finishPaymentUrl`** | Where the customer's browser is sent after finishing on the hosted page. A user-experience convenience only, **not** a payment confirmation. |
| **Payment token** | A saved-card reference used for repeat and recurring payments. |
| **3-D Secure (3DS)** | Cardholder authentication (for example an OTP from the bank) done by the gateway during payment. |
| **Acquirer** | The bank that provisions your terminal and settles your payments. |

---

## 3. How a payment flows

Every payment follows the same lifecycle, whether the customer pays on the web or in an app:

1. **Create the payment.** Your backend calls Create Payment with the amount, currency and callback URLs. The gateway returns a payment object with a unique `paymentId` and a `formUrl`.
2. **Collect the payment.** The customer pays on the hosted page (`formUrl`) in a web flow, or inside your app through the Mobile Payment SDK.
3. **Authenticate.** The gateway runs 3-D Secure and any method-specific step, for example approving the charge in the SuperQi app.
4. **Authorize and finalize.** The issuing bank authorizes the funds, and the payment reaches a final status such as `SUCCESS`, `FAILED` or `AUTHENTICATION_FAILED`.
5. **Get notified.** The gateway sends a signed webhook to your `notificationUrl`. This is the source of truth for your backend.
6. **Confirm.** For extra safety, your backend confirms the outcome with Get Payment Status before releasing goods or services.

```
 Customer            Your backend                 QiCard gateway
    |   checkout          |                              |
    |-------------------->|  CreatePaymentAsync  ------->|
    |                     |<------- paymentId, formUrl --|
    |<--- redirect to formUrl                            |
    |------------- enters card, 3-D Secure ------------->|
    |                     |<----- webhook (X-Signature) -|
    |                     |  verify + GetPaymentStatus ->|
    |<-- redirect to finishPaymentUrl -------------------|
```

> **Webhooks are the source of truth.** Never mark an order as paid because the customer reached your `finishPaymentUrl`. Browsers close, apps get backgrounded, and networks drop. Treat the verified webhook as authoritative and reconcile with Get Payment Status.

---

## 4. Requirements

**Technical**
- .NET 9 or .NET 10
- A backend that can make HTTPS requests
- A **publicly reachable HTTPS** endpoint to receive webhooks (plain HTTP is not accepted)
- For in-app payments: an Android, iOS, Flutter or React Native project using QiCard's Mobile Payment SDK

**From QiCard (your acquirer)**
- Your **Terminal ID** (`X-Terminal-Id`)
- **Basic Auth credentials** (username and password), and/or a registered **RSA key pair** for signature authentication
- The **gateway's RSA public key**, to verify webhooks. Request it from Payment Gateway support.
- The **production base URL** when you go live (the public docs only list the sandbox)

---

## 5. Installation

```bash
dotnet add package QiPaymentSdk
```

Everything lives in two namespaces:

```csharp
using QiPaymentSdk;          // service, options, exceptions, signature helper
using QiPaymentSdk.Models;   // feature requests/responses, shared records, enums
```

---

## 6. Integration requirements

These rules come from the gateway and apply to every call. The SDK handles most of them for you.

| Rule | Detail | Handled by the SDK? |
|---|---|---|
| Terminal header | Every authenticated call must send `X-Terminal-Id`. | Yes, from `TerminalId`. |
| Unique `requestId` | Every request must carry a `requestId` that has **never been used before** on your terminal, including retries. QiCard recommends a random UUID v4, and will soon **require** UUID format. | Yes. Leave `RequestId` as `null` and a new UUID v4 is generated for each call. If you set it yourself, it must be a fresh UUID. |
| UTF-8 | Request data must be UTF-8 encoded. | Yes. |
| Amount format | Amounts are decimal numbers with a dot as the separator. | Yes. Amounts are C# `decimal` values. |
| Signature amounts | In the signature string, amounts use the currency's number of decimals (IQD → 3, e.g. `10.000`). | Yes. See [9.2](#92-signature-based-authentication). |
| Webhook URL | Must be public and HTTPS. | No, your responsibility. |
| Webhook response | Your webhook must answer `200 OK`, or the gateway keeps resending it. | No, your responsibility. See [section 15](#15-webhook-notifications). |

> **Retrying a failed call?** Always use a **new** `requestId`. Reusing one returns `PAYMENT_ALREADY_EXISTS` (10) or a similar error. When you leave `RequestId` null, each SDK call already gets a new one.

---

# Setup

## 7. Configuration

All settings are in `QiPaymentOptions`.

| Option | Type | Required | Default | Description |
|---|---|---|---|---|
| `TerminalId` | `string` | **Yes** | — | Merchant Terminal ID, sent as `X-Terminal-Id`. |
| `BaseUrl` | `string` | No | Sandbox URL | API base URL **including `/api/v1`**. Use the production URL from QiCard for live traffic. |
| `Username` | `string?` | For Basic Auth | `null` | Basic Auth username. |
| `Password` | `string?` | For Basic Auth | `null` | Basic Auth password. |
| `PrivateKey` | `string?` | No (optional signature auth) | `null` | Your RSA-2048 private key as **base64-encoded DER** (PKCS#8 or PKCS#1). |
| `GatewayPublicKey` | `string?` | For webhook verification | `null` | QiCard's RSA public key as **base64-encoded DER** (SubjectPublicKeyInfo or PKCS#1). |
| `DefaultCurrency` | `string` | No | `"IQD"` | Currency used to format amounts in refund and cancel signatures, which don't carry a currency themselves. |
| `Timeout` | `TimeSpan` | No | 30 seconds | HTTP timeout for gateway calls. |

**Headers the SDK sends:**

| Header | When |
|---|---|
| `X-Terminal-Id` | Always |
| `Accept: application/json` | Always |
| `Content-Type: application/json; charset=utf-8` | On requests with a body |
| `Authorization: Basic …` | When `Username` and `Password` are set |
| `X-Signature` | Only when `PrivateKey` is set (non-blank); otherwise no signature is made or sent |

You can set both Basic Auth and `PrivateKey`; both headers are then sent.

`QiPaymentEnvironments.SandboxUrl` holds the sandbox address: `https://uat-sandbox-3ds-api.qi.iq/api/v1`.

### 7.1 Key format

`PrivateKey` and `GatewayPublicKey` must be **base64 strings of the DER-encoded key**. PEM is **not** accepted, neither as raw text (`-----BEGIN …`) nor base64-encoded.

With keys generated as described in [9.2](#92-signature-based-authentication) (`rsakey.der`, `rsapubkey.der`):

```bash
base64 -i rsakey.der            # value for PrivateKey
```

```bash
base64 -i gateway-public.der    # value for GatewayPublicKey
```

If you only have PEM files, convert them first:

```bash
openssl rsa -in key.pem -outform der | base64            # private key
```

```bash
openssl rsa -pubin -in pub.pem -outform der | base64     # public key
```

An invalid key fails on the first call that needs it:

| Problem | Exception |
|---|---|
| The value isn't valid base64 (for example raw PEM text) | `FormatException` |
| Valid base64, but not a DER RSA key (for example base64 of a PEM file) | `CryptographicException` |

---

## 8. Registering the service

### 8.1 From `appsettings.json` (recommended)

```json
{
  "QiPayment": {
    "BaseUrl": "https://uat-sandbox-3ds-api.qi.iq/api/v1",
    "TerminalId": "<terminal id>",
    "Username": "<basic auth username>",
    "Password": "<basic auth password>",
    "PrivateKey": "<optional: base64 DER of your private key>",
    "GatewayPublicKey": "<base64 DER of the gateway public key>",
    "DefaultCurrency": "IQD",
    "Timeout": "00:00:30"
  }
}
```

```csharp
builder.Services.AddQiPayment(builder.Configuration.GetSection("QiPayment"));
```

Keep `Password` and `PrivateKey` out of source control. Use user-secrets in development, and environment variables (for example `QiPayment__Password`) or a secrets vault in production.

`AddQiPayment` throws `InvalidOperationException` when the section is missing, and `ArgumentException` when `TerminalId` is empty.

### 8.2 From code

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

### 8.3 Injecting the service

`AddQiPayment` registers `IQiPaymentService` as a **singleton**. Inject it wherever you need it:

```csharp
public sealed class CheckoutService(IQiPaymentService qi)
{
    public Task<CreatePayment.Response> StartAsync(Order order) =>
        qi.CreatePaymentAsync(new CreatePayment.Request
        {
            Amount = order.Total,
            Currency = "IQD",
            FinishPaymentUrl = $"https://shop.example/orders/{order.Id}/done",
            NotificationUrl = "https://shop.example/webhooks/qi"
        });
}
```

### 8.4 Without dependency injection

```csharp
var provider = new ServiceCollection()
    .AddQiPayment(new QiPaymentOptions { TerminalId = "...", Username = "...", Password = "..." })
    .BuildServiceProvider();

var qi = provider.GetRequiredService<IQiPaymentService>();
```

### 8.5 Customizing the HTTP client

The SDK uses a named `HttpClient`, `QiPaymentService.HttpClientName` (`"QiPayment"`). Add your own handlers, for example for logging or retries:

```csharp
builder.Services.AddTransient<QiLoggingHandler>();
builder.Services.AddHttpClient(QiPaymentService.HttpClientName)
    .AddHttpMessageHandler<QiLoggingHandler>();
```

> If you add automatic retries, remember that a retried **create, refund or cancel** reuses the same body and therefore the same `requestId`, which the gateway may reject as a duplicate. Prefer retrying at your application level by calling the SDK again, which generates a new `requestId`.

---

## 9. Authentication

The gateway supports two authentication methods. Choose one or use both.

### 9.1 Basic Authentication

The client sends a username and password in the `Authorization` header of every request. The header value is `Basic ` followed by the base64 encoding of `username:password`.

For example, with username `client123` and password `secretpass`:

```
client123:secretpass   →   base64   →   Y2xpZW50MTIzOnNlY3JldHBhc3M=
Authorization: Basic Y2xpZW50MTIzOnNlY3JldHBhc3M=
```

**With the SDK**, set `Username` and `Password`. The header is built and sent for you:

```csharp
builder.Services.AddQiPayment(new QiPaymentOptions
{
    TerminalId = "<terminal id>",
    Username = "client123",
    Password = "secretpass"
});
```

Never share your credentials, and never put them in a mobile app or front-end code.

### 9.2 Signature-based authentication

Signing is **optional**. If `PrivateKey` is null, empty or whitespace, the SDK doesn't sign anything and sends no `X-Signature` header; Basic Auth alone is used. Set `PrivateKey` only if signature auth is enabled for your terminal.

For stronger request integrity, each request is signed with an RSA-2048 private key. The gateway verifies the signature with your public key, so it can tell the request is genuine and hasn't been tampered with.

**How it works**

1. **Key pair:** an RSA-2048 private key is created (QiCard's docs describe it as generated by the Payment Gateway; it can also be generated as shown below), and the public key is derived from it.
2. **Registration:** you send the **public key** to the Payment Gateway, which registers it for your terminal.
3. **Signing:** for every request, a signature string is built from specific request values and signed with the private key (RSA with SHA-256, PKCS#1 v1.5 padding).
4. **Sending:** the base64 signature is sent in the `X-Signature` header.
5. **Verification:** the gateway rebuilds the string and checks the signature with the registered public key.

**Generating keys (OpenSSL)**

```bash
# Private key (PEM), then converted to DER
openssl genpkey -out rsakey.pem -algorithm RSA -pkeyopt rsa_keygen_bits:2048
openssl rsa -in rsakey.pem -inform pem -out rsakey.der -outform der

# Public key in DER, derived from the private key; send this one to QiCard
openssl rsa -in rsakey.der -inform der -pubout -outform der -out rsapubkey.der
```

Then configure the SDK with the base64 of the private key:

```bash
base64 -i rsakey.der
```

```csharp
builder.Services.AddQiPayment(new QiPaymentOptions
{
    TerminalId = "<terminal id>",
    PrivateKey = "<base64 of rsakey.der>"
});
```

From then on, every request carries `X-Signature`. You never build signature strings yourself.

**Signature string format**

The signed data is a list of request values joined with `|`, in a **strict order** per operation, encoded as UTF-8:

- A value that's missing or `null` is written as `-`.
- `amount` is written with the currency's number of decimals. For Iraqi dinar (IQD) that's **3**: `10` → `10.000`, `256.5` → `256.500`.
- `requestId` is always required.

| Operation | Endpoint | Fields, in order |
|---|---|---|
| Create payment | `POST /payment` | `terminalId` \| `requestId` \| `amount` \| `currency` \| `withoutAuthenticate` \| `recurrent` \| `paymentToken` |
| Get payment status | `GET /payment/{paymentId}/status` | `terminalId` \| `requestId` \| `paymentId` |
| Get status by request | `GET /payment/status/by/request/{paymentRequestId}` | `terminalId` \| `requestId` \| `paymentRequestId` |
| Refund payment | `POST /payment/{paymentId}/refund` | `terminalId` \| `requestId` \| `amount` \| `paymentId` |
| Refund by request | `POST /payment/refund/by/request/{paymentRequestId}` | `terminalId` \| `requestId` \| `amount` \| `paymentRequestId` |
| Cancel payment | `POST /payment/{paymentId}/cancel` | `terminalId` \| `requestId` \| `amount` \| `paymentId` |
| Cancel by request | `POST /payment/cancel/by/request/{paymentRequestId}` | `terminalId` \| `requestId` \| `amount` \| `paymentRequestId` |

**Example.** For terminal `012345` and this create request:

```json
{
  "requestId": "6b3d1423-644e-4ec7-92dd-b837e62294e4",
  "amount": 10,
  "currency": "IQD",
  "withoutAuthenticate": true
}
```

the signed string is:

```
012345|6b3d1423-644e-4ec7-92dd-b837e62294e4|10.000|IQD|true|-|-
```

(`recurrent` and `paymentToken` aren't in the request, so each becomes `-`.)

**Currency in refund and cancel signatures.** Refund and cancel requests don't include a currency, so the SDK formats their amount with `DefaultCurrency` (IQD unless you change it).

**Debugging a signature mismatch.** If signed calls fail with `BadCredentials` (27) while Basic Auth works, print the string the SDK signs and send it to QiCard support:

```csharp
var request = new CreatePayment.Request { RequestId = "...", Amount = 10m, Currency = "IQD" };
Console.WriteLine(QiSignature.ForCreatePayment("012345", request));
// 012345|...|10.000|IQD|-|-|-
```

See [section 24](#24-notes-and-limitations) for the parts of signature auth that QiCard's docs leave unclear.

---

# API

## 10. Payment object and statuses

Create Payment, Get Payment Status, Cancel Payment and webhooks all return the gateway's **payment object**. In the SDK, their response types derive from one shared record, `PaymentDetails`:

| SDK type | Returned by |
|---|---|
| `CreatePayment.Response` | `CreatePaymentAsync` |
| `GetPaymentStatus.Response` | `GetPaymentStatusAsync` |
| `CancelPayment.Response` | `CancelPaymentAsync` |
| `PaymentNotification.Request` | `ParseWebhook` (webhook body) |

### 10.1 `PaymentDetails` properties

| Property | JSON field | Type | Description |
|---|---|---|---|
| `RequestId` | `requestId` | `string?` | The `requestId` sent when the payment was created. |
| `PaymentId` | `paymentId` | `string?` | The gateway's transaction reference. Use it to query, refund or cancel. |
| `Status` | `status` | `PaymentStatus?` | Current status. See [10.2](#102-payment-statuses). |
| `IsSuccess` | — | `bool` | `true` when `Status == PaymentStatus.Success`. |
| `Canceled` | `canceled` | `bool?` | Whether the payment has been cancelled. Check it alongside `Status`. |
| `Amount` | `amount` | `decimal?` | Total amount, including any merchant fees. |
| `ConfirmedAmount` | `confirmedAmount` | `decimal?` | Amount actually confirmed (sent in webhooks). |
| `Currency` | `currency` | `string?` | ISO 4217 code, e.g. `IQD`. |
| `PaymentType` | `paymentType` | `PaymentType?` | How the customer paid, e.g. `PaymentType.Card`. |
| `CreationDate` | `creationDate` | `string?` | When the payment was created, ISO 8601 (e.g. `2025-02-26T17:13:51`). Kept as the raw string because webhook verification uses it exactly as sent. |
| `FormUrl` | `formUrl` | `string?` | The hosted payment page. Redirect the customer here. |
| `WithoutAuthenticate` | `withoutAuthenticate` | `bool?` | `false` means the 3-D Secure challenge was enabled. |
| `Cancels` | `cancels` | `IReadOnlyList<CancelOperation>?` | Cancel attempts on this payment. |
| `Details` | `details` | `OperationDetails?` | Processing details from the card network. |
| `PaymentToken` | `paymentToken` | `PaymentToken?` | The saved-card token, when one was requested and issued. See [section 16](#16-payment-tokenization-saved-cards). |
| `AdditionalInfo` | `additionalInfo` | `Dictionary<string, JsonElement>?` | The key/value data you sent in `AdditionalInfo` when creating the payment. |

**`OperationDetails`**

| Property | JSON field | Description |
|---|---|---|
| `ResultCode` | `resultCode` | Processing result code (`00` = approved). |
| `ResultDescription` | `resultDescription` | Text for the result code. |
| `Rrn` | `rrn` | Retrieval Reference Number from the card network. |
| `ExternalRrn` | `externalRrn` | External reference number. |
| `AuthId` | `authId` | Authorization code from the issuer. |
| `AuthDate` | `authDate` | When the authorization happened. |
| `MaskedPan` | `maskedPan` | Masked card number, e.g. `521372******8582`. |
| `PaymentSystem` | `paymentSystem` | Card scheme, e.g. `VISA`, `MASTER_CARD`. |
| `CustomDetails` | `customDetails` | Extra provider-specific values, e.g. `octLimitBalance`. |

**`CancelOperation`**

| Property | JSON field | Description |
|---|---|---|
| `RequestId` | `requestId` | The `requestId` of the cancel call. |
| `Created` | `created` | When the cancel was made. |
| `Successfully` | `successfully` | Whether that cancel succeeded. |
| `Amount` | `amount` | Amount cancelled. |

Reading back your own `AdditionalInfo`:

```csharp
var orderId = payment.AdditionalInfo?["orderId"].GetString();
```

### 10.2 Payment statuses

| `PaymentStatus` | Gateway value | Meaning |
|---|---|---|
| `Created` | `CREATED` | Created; the customer hasn't finished paying yet. |
| `Success` | `SUCCESS` | Paid successfully. |
| `Failed` | `FAILED` | Declined or failed. |
| `AuthenticationFailed` | `AUTHENTICATION_FAILED` | 3-D Secure authentication failed. |
| `Unknown` | anything else | A value this SDK version doesn't recognize (QiCard's webhook docs also mention a "pending" state). Re-check with Get Payment Status, or contact support. |

`Status` is `null` if the response had no `status` field.

**Deciding whether an order is paid:**

```csharp
bool paid = payment.IsSuccess && payment.Canceled != true;
```

---

## 11. Create Payment

Creates a payment and returns the payment object, including `formUrl`, the link to the hosted payment page. The same call is also used to save cards and to charge saved cards ([section 16](#16-payment-tokenization-saved-cards)).

| | |
|---|---|
| **Gateway endpoint** | `POST {BaseUrl}/payment` |
| **SDK method** | `Task<CreatePayment.Response> CreatePaymentAsync(CreatePayment.Request request, CancellationToken cancellationToken = default)` |
| **Signature fields** | `terminalId \| requestId \| amount \| currency \| withoutAuthenticate \| recurrent \| paymentToken` |

### 11.1 Example

```csharp
var payment = await qi.CreatePaymentAsync(new CreatePayment.Request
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
        Email = "ali@example.com",
        City = "Baghdad"
    },
    AdditionalInfo = new() { ["orderId"] = "1001" }
});

// Save both IDs with the order
order.QiPaymentId = payment.PaymentId;
order.QiRequestId = payment.RequestId;

return Redirect(payment.FormUrl!);
```

The SDK sends this request:

```http
POST /api/v1/payment
X-Terminal-Id: <terminal id>
Authorization: Basic <base64 username:password>
Content-Type: application/json; charset=utf-8

{
  "requestId": "3f2c8a91-1b7e-4d0a-9c55-2e6f4b8d7a10",
  "amount": 25000,
  "currency": "IQD",
  "locale": "en_US",
  "finishPaymentUrl": "https://shop.example/checkout/finish?order=1001",
  "notificationUrl": "https://shop.example/webhooks/qi",
  "customerInfo": {
    "firstName": "Ali",
    "lastName": "Hassan",
    "phone": "9647xxxxxxxxx",
    "email": "ali@example.com",
    "city": "Baghdad"
  },
  "additionalInfo": { "orderId": "1001" }
}
```

and the gateway answers `200 OK`:

```json
{
  "requestId": "3f2c8a91-1b7e-4d0a-9c55-2e6f4b8d7a10",
  "paymentId": "a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57",
  "status": "CREATED",
  "canceled": false,
  "amount": 25000.0,
  "currency": "IQD",
  "creationDate": "2026-01-15T10:24:03Z",
  "formUrl": "https://uat-sandbox-3ds-api.qi.iq/api/v1/payment/a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57",
  "additionalInfo": { "orderId": "1001" }
}
```

### 11.2 `CreatePayment.Request` fields

Properties left `null` are **not sent**. `FinishPaymentUrl` and `NotificationUrl` are also left out when they're empty or whitespace.

| Property | JSON field | Type | Required | Description |
|---|---|---|---|---|
| `RequestId` | `requestId` | `string?` | Generated | Unique ID for this request. Leave `null` and the SDK generates a UUID v4. Must never repeat on your terminal. |
| `Amount` | `amount` | `decimal?` | Yes* | Total amount, including any merchant fees or commissions. *Must be `null` when `NonPaymentOperation` is `true` (saving a card without charging it). |
| `Currency` | `currency` | `string` | **Yes** | ISO 4217 code, exactly 3 letters, e.g. `"IQD"`. |
| `Locale` | `locale` | `string?` | No | Language of the payment page, e.g. `"en_US"`. The terminal's default is used when omitted. |
| `Fees` | `fees` | `decimal?` | No | Merchant fees (two decimal places). |
| `FinishPaymentUrl` | `finishPaymentUrl` | `string?` | See note | Where the customer's browser is sent after the payment (max 1024 characters). The redirect happens client-side. |
| `NotificationUrl` | `notificationUrl` | `string?` | See note | Your public HTTPS webhook URL. The gateway POSTs the updated payment object here. Without it, no webhook is sent and you must poll Get Payment Status. |
| `CustomerInfo` | `customerInfo` | `CustomerInfo?` | No | Details of the paying customer, so you can see who paid. See [11.3](#113-customerinfo). |
| `BrowserInfo` | `browserInfo` | `Dictionary<string, object?>?` | No | Details of the customer's browser. Optional, but if you send it, the gateway requires its mandatory fields and otherwise returns a bad request. |
| `AdditionalInfo` | `additionalInfo` | `Dictionary<string, string>?` | No | Your own key/value data, returned on the payment and in webhooks (e.g. your order ID). |
| `AppChannel` | `appChannel` | `bool?` | No | `true` for payments completed in a mobile app through QiCard's Mobile SDK. Default `false`. See [section 17](#17-mobile-app-payments-and-pay-with-superqi). |
| `WithoutAuthenticate` | `withoutAuthenticate` | `bool?` | No | `false` (default) keeps the 3-D Secure challenge enabled. |
| `NeedPaymentToken` | `needPaymentToken` | `bool?` | No | `true` asks the gateway to issue a reusable card token from this operation. Required when `NonPaymentOperation` is `true`. |
| `TokenType` | `tokenType` | `TokenType?` | No | The type of token you want: `Auth`, `NonRecur` or `Unauth`. See [16.2](#162-token-types). |
| `NonPaymentOperation` | `nonPaymentOperation` | `bool?` | No | `true` saves the card without charging it (processed as a 0 IQD operation). `Amount` must be `null` and `NeedPaymentToken` must be `true`. |
| `Recurrent` | `recurrent` | `bool?` | No | `true` for a recurring, merchant-initiated charge on a saved `AUTH` token without the customer present. |
| `PaymentData` | `paymentData` | `PaymentData?` | No | The payment method. Use `PaymentData.FromToken(token)` to charge a saved card. |

> **About `FinishPaymentUrl` and `NotificationUrl`:** QiCard's docs list both as required. The SDK lets you leave them out, for example if your terminal has default URLs configured. If the gateway rejects a request without them, you get `ValidationError` (21).

### 11.3 `CustomerInfo`

All fields are optional.

| Property | JSON field | Example |
|---|---|---|
| `FirstName` | `firstName` | `John` |
| `MiddleName` | `middleName` | `Mark` |
| `LastName` | `lastName` | `Doe` |
| `Phone` | `phone` | `009647xxxxxxxxx` |
| `Email` | `email` | `j.doe@example.com` |
| `AccountId` | `accountId` | Your customer account ID, e.g. `j.doe` |
| `AccountNumber` | `accountNumber` | Your customer account number |
| `Address` | `address` | `57th street 26` |
| `City` | `city` | `Baghdad` |

### 11.4 `PaymentData`

| Property | JSON field | Type | Description |
|---|---|---|---|
| `PaymentType` | `paymentType` | `PaymentType` | `PaymentType.Card` or `PaymentType.PaymentToken`. |
| `PaymentToken` | `paymentToken` | `string?` | The saved token (max 100 characters) when `PaymentType` is `PaymentToken`. |

`PaymentData.FromToken("…")` builds `{ PaymentType = PaymentToken, PaymentToken = "…" }`.

### 11.5 Response

`CreatePayment.Response` is the payment object described in [10.1](#101-paymentdetails-properties). Right after creation, `Status` is normally `Created`. Store `PaymentId` and `RequestId`, then send the customer to `FormUrl`.

### 11.6 Common errors

| Code | When |
|---|---|
| 9 `TerminalNotFound` | Wrong `TerminalId`. |
| 10 `PaymentAlreadyExists` | The `requestId` was used before. |
| 21 `ValidationError` | A field is missing or invalid (e.g. wrong currency, `BrowserInfo` missing mandatory fields). |
| 27 `BadCredentials` | Wrong username/password, or a bad signature. |
| 31, 32, 35 | Token problems. See [16.7](#167-token-error-codes). |

---

## 12. Get Payment Status

Returns the current payment object. Use it to confirm a result before delivering goods, to reconcile, or to find a payment whose create call timed out.

| | |
|---|---|
| **Gateway endpoints** | `GET {BaseUrl}/payment/{paymentId}/status` <br> `GET {BaseUrl}/payment/status/by/request/{paymentRequestId}` |
| **SDK method** | `Task<GetPaymentStatus.Response> GetPaymentStatusAsync(GetPaymentStatus.Request request, CancellationToken cancellationToken = default)` |
| **Signature fields** | `terminalId \| requestId \| paymentId` (or `paymentRequestId`) |

### 12.1 `GetPaymentStatus.Request`

Set **exactly one** of the two. Setting neither or both throws `ArgumentException`.

| Property | Type | Description |
|---|---|---|
| `PaymentId` | `string?` | The gateway's payment ID. Uses `/payment/{paymentId}/status`. |
| `PaymentRequestId` | `string?` | The `requestId` you sent when creating the payment. Uses `/payment/status/by/request/{paymentRequestId}`. |

### 12.2 Example

```csharp
var payment = await qi.GetPaymentStatusAsync(new GetPaymentStatus.Request
{
    PaymentId = order.QiPaymentId
});

// Or, when you never received the paymentId (e.g. the create call timed out):
var payment = await qi.GetPaymentStatusAsync(new GetPaymentStatus.Request
{
    PaymentRequestId = order.QiRequestId
});

if (payment.IsSuccess && payment.Canceled != true)
{
    await orders.MarkPaidAsync(order.Id);
}
```

Gateway response (`200 OK`):

```json
{
  "requestId": "3f2c8a91-1b7e-4d0a-9c55-2e6f4b8d7a10",
  "paymentId": "a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57",
  "status": "SUCCESS",
  "canceled": false,
  "amount": 25000.0,
  "currency": "IQD",
  "creationDate": "2026-01-15T10:24:03Z",
  "formUrl": "https://uat-sandbox-3ds-api.qi.iq/api/v1/payment/a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57",
  "additionalInfo": { "orderId": "1001" }
}
```

The response is `GetPaymentStatus.Response` (see [10.1](#101-paymentdetails-properties)).

**Common errors:** 12 `PaymentNotFound` (wrong ID, or the payment belongs to another terminal or environment), 27 `BadCredentials`.

---

## 13. Refund Payment

Returns money to the customer, fully or partially. For a two-stage payment, a refund is possible after confirmation. **The total of all refunds can't exceed the payment amount.**

| | |
|---|---|
| **Gateway endpoints** | `POST {BaseUrl}/payment/{paymentId}/refund` <br> `POST {BaseUrl}/payment/refund/by/request/{paymentRequestId}` |
| **SDK method** | `Task<RefundPayment.Response> RefundPaymentAsync(RefundPayment.Request request, CancellationToken cancellationToken = default)` |
| **Signature fields** | `terminalId \| requestId \| amount \| paymentId` (or `paymentRequestId`) |

### 13.1 `RefundPayment.Request`

| Property | JSON field | Type | Required | Description |
|---|---|---|---|---|
| `PaymentId` | — (URL) | `string?` | One of these two | The gateway's payment ID. |
| `PaymentRequestId` | — (URL) | `string?` | One of these two | The `requestId` used when the payment was created. |
| `Amount` | `amount` | `decimal` | **Yes** | Amount to refund. |
| `RequestId` | `requestId` | `string?` | Generated | Unique ID of this refund call. Generated when `null`. |
| `Message` | `message` | `string?` | No | Free text, e.g. the reason for the refund. |
| `ExtParams` | `extParams` | `Dictionary<string, object?>?` | No | Optional extra parameters, e.g. `phone`, `recipientBankId`, `processRefundAsOct`. |

`PaymentId` and `PaymentRequestId` go into the URL, not the body. Set exactly one, or `ArgumentException` is thrown.

### 13.2 Example

```csharp
var refund = await qi.RefundPaymentAsync(new RefundPayment.Request
{
    PaymentId = order.QiPaymentId,
    Amount = 5_000m,
    Message = "Customer returned one item"
});

if (refund.IsSuccess)
{
    order.Refunds.Add(new OrderRefund(refund.RefundId!, refund.Amount ?? 0));
}
```

The SDK sends:

```http
POST /api/v1/payment/a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57/refund
Content-Type: application/json; charset=utf-8

{
  "requestId": "9d0e4b2a-7c61-4f3e-b8a5-1e2d3c4b5a69",
  "amount": 5000,
  "message": "Customer returned one item"
}
```

Gateway response (`200 OK`):

```json
{
  "refundId": "c4e9a1d2-3b5f-4a7c-9e8d-0f1a2b3c4d5e",
  "requestId": "9d0e4b2a-7c61-4f3e-b8a5-1e2d3c4b5a69",
  "paymentId": "a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57",
  "amount": 5000.0,
  "status": "SUCCESS",
  "canceled": false,
  "currency": "IQD",
  "creationDate": "2026-01-16T09:12:44Z",
  "message": "Customer returned one item",
  "details": {
    "resultCode": "00",
    "resultDescription": "Successfully",
    "rrn": "433726493310",
    "authId": "39827334",
    "authDate": "2026-01-16T09:12:44Z",
    "maskedPan": "521372******8582",
    "paymentSystem": "MASTER_CARD"
  }
}
```

### 13.3 `RefundPayment.Response`

| Property | JSON field | Type | Description |
|---|---|---|---|
| `RefundId` | `refundId` | `string?` | Reference of this refund. |
| `RequestId` | `requestId` | `string?` | The `requestId` of the refund call. |
| `PaymentId` | `paymentId` | `string?` | The refunded payment. |
| `Amount` | `amount` | `decimal?` | Refunded amount. |
| `Status` | `status` | `PaymentStatus?` | Refund status. |
| `IsSuccess` | — | `bool` | `Status == PaymentStatus.Success`. |
| `Canceled` | `canceled` | `bool?` | Whether the payment is cancelled. |
| `Currency` | `currency` | `string?` | ISO 4217 code. |
| `CreationDate` | `creationDate` | `string?` | When the refund was created. |
| `Message` | `message` | `string?` | The message you sent. |
| `Details` | `details` | `OperationDetails?` | Processing details (see [10.1](#101-paymentdetails-properties)). |
| `AdditionalInfo` | `additionalInfo` | `Dictionary<string, JsonElement>?` | Extra data. |

**Common errors:** 18 `RefundsNotAllowed`, 20 `RefundError`, 22 `IncorrectPaymentState` (e.g. the payment wasn't successful), 12 `PaymentNotFound`.

---

## 14. Cancel Payment

Cancels (voids) a payment. A payment can be cancelled if it hasn't entered processing yet, or if it completed successfully and is awaiting confirmation. To return money from a settled payment, use [Refund](#13-refund-payment).

| | |
|---|---|
| **Gateway endpoints** | `POST {BaseUrl}/payment/{paymentId}/cancel` <br> `POST {BaseUrl}/payment/cancel/by/request/{paymentRequestId}` |
| **SDK method** | `Task<CancelPayment.Response> CancelPaymentAsync(CancelPayment.Request request, CancellationToken cancellationToken = default)` |
| **Signature fields** | `terminalId \| requestId \| amount \| paymentId` (or `paymentRequestId`) |

### 14.1 `CancelPayment.Request`

| Property | JSON field | Type | Required | Description |
|---|---|---|---|---|
| `PaymentId` | — (URL) | `string?` | One of these two | The gateway's payment ID. |
| `PaymentRequestId` | — (URL) | `string?` | One of these two | The `requestId` used when the payment was created. |
| `RequestId` | `requestId` | `string?` | Generated | Unique ID of this cancel call. Generated when `null`. |
| `Amount` | `amount` | `decimal?` | No | Amount to cancel. Not in QiCard's documented body, but part of the cancel signature. |

### 14.2 Example

```csharp
var payment = await qi.CancelPaymentAsync(new CancelPayment.Request
{
    PaymentId = order.QiPaymentId
});

if (payment.Canceled == true)
{
    order.MarkCancelled();
}
```

The SDK sends `POST /api/v1/payment/{paymentId}/cancel` with body `{ "requestId": "<new uuid>" }`. Gateway response (`200 OK`):

```json
{
  "requestId": "3f2c8a91-1b7e-4d0a-9c55-2e6f4b8d7a10",
  "paymentId": "a71c0f3e-58d2-4b9a-8e14-6c3f2d9b0e57",
  "status": "CREATED",
  "canceled": true,
  "amount": 25000.0,
  "currency": "IQD",
  "creationDate": "2026-01-15T10:24:03",
  "cancels": [
    {
      "requestId": "5b6c7d8e-9f0a-4b1c-8d2e-3f4a5b6c7d8e",
      "created": "2026-01-15T10:31:47",
      "successfully": true,
      "amount": 25000.0
    }
  ],
  "withoutAuthenticate": false,
  "additionalInfo": {}
}
```

The response is `CancelPayment.Response` (see [10.1](#101-paymentdetails-properties)). Check `Canceled`, and `Cancels` for the attempt details.

**Common errors:** 15 `CanNotCancelPayment`, 3 `OrderAlreadyCancelled`, 22 `IncorrectPaymentState`.

---

## 15. Webhook notifications

When a payment's status changes, the gateway sends an HTTP `POST` to the `notificationUrl` you gave when creating it. Webhooks keep your system in sync even if the customer closes the browser.

### 15.1 Enabling webhooks

1. Pass your endpoint as `NotificationUrl` on every Create Payment call.
2. The URL must be **publicly reachable** on the internet and use **HTTPS** with a valid certificate. HTTP is not accepted.
3. The endpoint must not require authentication that the gateway can't pass.
4. **Always respond `200 OK`.** If you don't, the gateway keeps resending the same notification. Because of these retries, your handler must be **idempotent**: processing the same payment twice must be harmless.

### 15.2 What the gateway sends

**Header**

| Header | Content |
|---|---|
| `X-Signature` | Base64 RSA-SHA256 signature, made with the gateway's private key. |

**Body**: the full payment object as JSON, for example:

```json
{
  "requestId": "20250226-171349-023",
  "paymentId": "935e93e1-c74b-45ac-8e95-e11e817eb48f",
  "status": "SUCCESS",
  "canceled": false,
  "amount": 3000,
  "confirmedAmount": 3000,
  "currency": "IQD",
  "paymentType": "CARD",
  "creationDate": "2025-02-26T17:13:51",
  "details": {
    "resultCode": "00",
    "rrn": "505700009817",
    "authId": "123456",
    "authDate": "2025-02-26T17:21:06",
    "maskedPan": "521372******8582",
    "paymentSystem": "MASTER_CARD"
  },
  "withoutAuthenticate": false,
  "additionalInfo": {}
}
```

Use `status` and `paymentId` to update the order in your system.

### 15.3 SDK methods

```csharp
bool VerifyWebhookSignature(string rawBody, string signature);
PaymentNotification.Request ParseWebhook(string rawBody);
```

| Method | Behavior |
|---|---|
| `VerifyWebhookSignature` | Returns `true` only for a genuine, untampered notification. Returns `false` for a wrong signature, an empty or non-base64 signature, an empty body, or a body that isn't a JSON object; it never throws for these. Throws `InvalidOperationException` if `GatewayPublicKey` isn't configured. |
| `ParseWebhook` | Deserializes the body into `PaymentNotification.Request` (the payment object from [10.1](#101-paymentdetails-properties)). Throws `JsonException` for invalid JSON. |

**Pass the raw body exactly as received.** Read it as a string before any model binding.

### 15.4 Example: ASP.NET Core minimal API

```csharp
app.MapPost("/webhooks/qi", async (HttpRequest request, IQiPaymentService qi, OrderService orders) =>
{
    using var reader = new StreamReader(request.Body);
    var rawBody = await reader.ReadToEndAsync();
    var signature = request.Headers["X-Signature"].ToString();

    if (!qi.VerifyWebhookSignature(rawBody, signature))
        return Results.Unauthorized();

    var notification = qi.ParseWebhook(rawBody);

    // Recommended: confirm the result with the API before fulfilling
    var payment = await qi.GetPaymentStatusAsync(new GetPaymentStatus.Request
    {
        PaymentId = notification.PaymentId
    });

    if (payment.IsSuccess && payment.Canceled != true)
        await orders.MarkPaidAsync(payment.PaymentId!);          // must be idempotent
    else
        await orders.MarkFailedAsync(payment.PaymentId!, payment.Status);

    return Results.Ok();
});
```

### 15.5 Example: MVC controller

```csharp
[ApiController]
[Route("webhooks/qi")]
public sealed class QiWebhookController(IQiPaymentService qi, OrderService orders) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive()
    {
        using var reader = new StreamReader(Request.Body);
        var rawBody = await reader.ReadToEndAsync();

        if (!qi.VerifyWebhookSignature(rawBody, Request.Headers["X-Signature"].ToString()))
            return Unauthorized();

        var notification = qi.ParseWebhook(rawBody);
        await orders.HandleQiNotificationAsync(notification);
        return Ok();
    }
}
```

### 15.6 How verification works

The SDK follows QiCard's reference implementation:

1. **Build the data string** from five fields of the body, joined with `|`:

   | Position | Field | Rule |
   |---|---|---|
   | 1 | `paymentId` | As sent; `-` if missing. |
   | 2 | `amount` | The number as sent, followed by `.000` (e.g. `10000` → `10000.000`); `-` if missing or zero. |
   | 3 | `currency` | As sent; `-` if missing. |
   | 4 | `creationDate` | As sent; `-` if missing. |
   | 5 | `status` | As sent; `-` if missing. |

   For the body `{"paymentId":"b91e8d70-1ab7-4275-85a2-61f7dbb31410","status":"SUCCESS","amount":10000,"currency":"IQD","creationDate":"2025-01-13T21:25:19"}` the string is:

   ```
   b91e8d70-1ab7-4275-85a2-61f7dbb31410|10000.000|IQD|2025-01-13T21:25:19|SUCCESS
   ```

2. **Verify** the base64-decoded `X-Signature` over that string with the gateway's public key (RSA, SHA-256, PKCS#1 v1.5).

`QiSignature.ForWebhook(rawBody)` returns the string from step 1, which helps when investigating a failed verification.

### 15.7 Best practices

- Store the gateway public key securely, like any other configuration secret.
- Log both successful and failed verifications, to help with monitoring and debugging.
- Return `200 OK` quickly. Do slow work (emails, fulfillment) in the background.
- Treat a notification as a hint and confirm with Get Payment Status before releasing goods.
- Expect duplicates and out-of-order delivery; make updates idempotent.

---

## 16. Payment tokenization (saved cards)

Tokenization saves a customer's card as a **payment token**: a reusable reference to the card. Returning customers can pay in one step, and you can charge subscriptions without the customer present. Card numbers still never touch your servers.

> QiCard's dedicated tokenization guide pages have been removed from its public docs since this SDK was written, but the token fields are still documented on the Create Payment page. The block-token endpoint below was documented only in the removed pages. Confirm the details with QiCard before relying on them.

### 16.1 Enable tokenization on your terminal

Ask the Payment Gateway team to enable **tokenization** on your terminal, and **recurring payments** too if you plan merchant-initiated charges. If token requests fail even though they match this guide, this is the first thing to check.

### 16.2 Token types

| `TokenType` | Gateway value | Authenticated | Customer-initiated payments | Recurring payments (`Recurrent = true`) |
|---|---|---|---|---|
| `Auth` | `AUTH` | Yes | Yes | Yes |
| `NonRecur` | `NON_RECUR` | Yes | Yes | No |
| `Unauth` | `UNAUTH` | No | Yes, but the customer must authenticate each payment | No |

Types are listed in descending order of capability. **You never receive a more capable token than you request, but you can receive a less capable one**, depending on how the customer authenticated. Always check `PaymentToken.Type` before using a token.

### 16.3 Save a card

**While charging it.** Add `NeedPaymentToken` (and optionally `TokenType`) to a normal payment:

```csharp
var payment = await qi.CreatePaymentAsync(new CreatePayment.Request
{
    Amount = 25_000m,
    Currency = "IQD",
    NeedPaymentToken = true,
    TokenType = TokenType.Auth,
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});

return Redirect(payment.FormUrl!);
```

**Without charging it.** Use a non-payment operation. It's processed as a 0 IQD payment, so `Amount` must stay `null`, and `NeedPaymentToken` must be `true`:

```csharp
var save = await qi.CreatePaymentAsync(new CreatePayment.Request
{
    Currency = "IQD",
    NonPaymentOperation = true,
    NeedPaymentToken = true,
    TokenType = TokenType.Auth,
    FinishPaymentUrl = "https://shop.example/cards/saved",
    NotificationUrl = "https://shop.example/webhooks/qi"
});

return Redirect(save.FormUrl!);   // the customer enters the card on QiCard's page
```

### 16.4 Receive the token

After a successful tokenization, the payment object in the webhook and in Get Payment Status includes a `paymentToken` object:

```json
"paymentToken": {
  "token": "48b85aa5-e7a6-5ccc-9466-703472aa7541",
  "type": "AUTH",
  "validTo": "2032-01-31",
  "blocked": false
}
```

| Property | JSON field | Type | Description |
|---|---|---|---|
| `Token` | `token` | `string?` | The token value. Store it against your customer and send it as `PaymentData.PaymentToken` to charge the card later. |
| `Type` | `type` | `TokenType?` | The issued type. May be less capable than you requested. |
| `ValidTo` | `validTo` | `string?` | Last date the token can be used, e.g. `2032-01-31`. |
| `Blocked` | `blocked` | `bool?` | `true` if the token was blocked and can't be used. |

```csharp
var notification = qi.ParseWebhook(rawBody);

if (notification.IsSuccess && notification.PaymentToken is { Blocked: not true } token)
{
    await cards.SaveAsync(customerId,
        token: token.Token!,
        type: token.Type,                       // TokenType.Auth / NonRecur / Unauth
        validTo: token.ValidTo,
        maskedPan: notification.Details?.MaskedPan);
}
```

Store tokens securely, linked to the right customer, and never show the full token value to anyone.

### 16.5 Pay with a saved token

Call Create Payment with the token in `PaymentData` instead of letting the customer type a card. Before you start, make sure the token isn't blocked, and for recurring payments that its type is `Auth` and recurring is enabled on your terminal.

**Customer present** (e.g. picks a saved card at checkout):

```csharp
var payment = await qi.CreatePaymentAsync(new CreatePayment.Request
{
    Amount = 10_000m,
    Currency = "IQD",
    PaymentData = PaymentData.FromToken(savedToken),
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});

// The customer may still need to authenticate, e.g. with an Unauth token
if (payment.Status == PaymentStatus.Created && payment.FormUrl is not null)
    return Redirect(payment.FormUrl);
```

**Recurring, merchant-initiated** (e.g. a subscription renewal, customer not present; requires an `Auth` token):

```csharp
await qi.CreatePaymentAsync(new CreatePayment.Request
{
    Amount = 10_000m,
    Currency = "IQD",
    Recurrent = true,
    PaymentData = PaymentData.FromToken(savedAuthToken),
    FinishPaymentUrl = "https://shop.example/finish",
    NotificationUrl = "https://shop.example/webhooks/qi"
});
```

The SDK sends:

```json
{
  "requestId": "<uuid>",
  "amount": 10000,
  "currency": "IQD",
  "recurrent": true,
  "paymentData": {
    "paymentType": "PAYMENT_TOKEN",
    "paymentToken": "48b85aa5-e7a6-5ccc-9466-703472aa7541"
  },
  "finishPaymentUrl": "https://shop.example/finish",
  "notificationUrl": "https://shop.example/webhooks/qi"
}
```

**Choosing `Recurrent`:**

| Scenario | `Recurrent` | Usable token types |
|---|---|---|
| Scheduled charge without the customer present (subscriptions, monthly bills) | `true` | `Auth` |
| Customer present and picks a saved card | `false` or `null` | `Auth`, `NonRecur`, `Unauth` |

A payment with an `Unauth` token still needs the customer to authenticate, so it only works when the customer is there to complete the hosted page.

**Handling the result:** the response is the same payment object as for any Create Payment. Save `PaymentId`, redirect to `FormUrl` if the customer must authenticate, and wait for the webhook as the source of truth. Token payments can be refunded and cancelled like any other payment.

**Signature auth:** `recurrent` and `paymentToken` are part of the create signature (after `withoutAuthenticate`). The SDK includes them automatically.

### 16.6 Block a token

Blocking deactivates a token permanently, so it can't be used for any further payment. Block a token when the customer removes the saved card, closes their account, or you suspect the token or account is compromised. To use the same card again, the customer must save it again, which issues a **new** token.

| | |
|---|---|
| **Gateway endpoint** | `POST {BaseUrl}/token/{token}/block` |
| **SDK method** | `Task<BlockToken.Response> BlockTokenAsync(BlockToken.Request request, CancellationToken cancellationToken = default)` |

**`BlockToken.Request`**

| Property | JSON field | Type | Required | Description |
|---|---|---|---|---|
| `Token` | — (URL) | `string` | **Yes** | The token to block; the same value you send as `PaymentData.PaymentToken`. |
| `RequestId` | `requestId` | `string?` | Generated | Unique ID of this call. Generated when `null`. |

**`BlockToken.Response`**

| Property | Type | Description |
|---|---|---|
| `Token` | `string` | The token that was blocked. The gateway documents no success body, so the SDK echoes the token back. A failure throws `QiPaymentException`. |

```csharp
await qi.BlockTokenAsync(new BlockToken.Request { Token = savedToken });
await cards.DeleteAsync(customerId, savedToken);
```

**After blocking:** remove the token from your records (or mark it blocked) so you stop offering or charging it, cancel any recurring charges scheduled with it, and ask the customer to save the card again if they still want to pay by card.

### 16.7 Token error codes

| Code | Enum | What to check |
|---|---|---|
| 31 | `TokenNotFound` | The gateway has no such token. Send the value exactly as you received it in `PaymentToken.Token`, to the same terminal and environment (sandbox or production) that issued it. |
| 32 | `TokenProcessNotAllowed` | The token's type doesn't allow the operation, e.g. a recurring charge (`Recurrent = true`) with a token that isn't `Auth`. Check `PaymentToken.Type` first. |
| 35 | `InvalidTokenType` | `TokenType` isn't `AUTH`, `NON_RECUR` or `UNAUTH`. With the SDK's enum this only happens if you send `TokenType.Unknown`, which the SDK already refuses. |

---

## 17. Mobile app payments and Pay with SuperQi

### 17.1 How in-app payments work

QiCard's **Mobile Payment SDK** (Android, iOS, Flutter, React Native) shows PCI-compliant payment screens inside your app, so customers never leave for a browser. It supports card payments, saved-card tokens, Pay with SuperQi, theming, and English, Arabic and Kurdish with RTL support.

Your **backend** still creates the payment, using this SDK:

1. **Create the payment** with `AppChannel = true`. This enables the mobile payment channel and tells the gateway the payment is completed in an app.
2. **Send the result to the app**: the app passes `PaymentId`, `RequestId` and `Amount` to the Mobile SDK's `processPayment` method, which shows the payment form.
3. **The customer pays**: by card, saved card, or SuperQi wallet.
4. **The Mobile SDK returns a result** to the app and shows a success or failure screen.
5. **The gateway sends a webhook** to your backend. Handle it exactly as in [section 15](#15-webhook-notifications).
6. **The app updates its UI** (e.g. "Order placed").

```csharp
// Backend endpoint called by your mobile app
app.MapPost("/api/checkout/{orderId}/pay", async (string orderId, IQiPaymentService qi, OrderService orders) =>
{
    var order = await orders.GetAsync(orderId);

    var payment = await qi.CreatePaymentAsync(new CreatePayment.Request
    {
        Amount = order.Total,
        Currency = "IQD",
        AppChannel = true,                                   // required for Mobile SDK payments
        NotificationUrl = "https://shop.example/webhooks/qi",
        AdditionalInfo = new() { ["orderId"] = orderId }
    });

    await orders.AttachPaymentAsync(orderId, payment.PaymentId!, payment.RequestId!);

    // The app passes these to the Mobile SDK's processPayment
    return Results.Ok(new { payment.PaymentId, payment.RequestId, payment.Amount });
});
```

> **Important:** if you forget `AppChannel = true`, the Mobile SDK fails with the gateway error "payment is not in app channel".

Keep your gateway credentials on the server. Never ship them inside the app.

### 17.2 Pay with SuperQi

Pay with SuperQi lets customers pay from their SuperQi wallet instead of entering a card. It's offered **through the Mobile Payment SDK** (version 2.0.2 and later; same-device deep links from 2.0.4). Inside the Mobile SDK the method is called `ALIPAY`, an internal name only; customers always see "Pay with SuperQi".

The customer completes a SuperQi payment either by **scanning a QR code** with the SuperQi app, or through a **deep link** that opens the SuperQi app on the same phone and returns to your app afterwards.

**Nothing changes on your backend.** You create the payment with `AppChannel = true` exactly as above; the wallet method is enabled in the Mobile SDK's configuration (`availablePaymentMethods`, `paymentMethodChoice`, `aliPaySettings`). Webhooks, status checks, refunds and cancels work the same as for cards.

The payment object for a wallet payment may carry a `paymentType` value this SDK doesn't list; it then reads as `PaymentType.Unknown` rather than failing (see [23.4](#234-enums)).

---

## 18. Error handling and error codes

### 18.1 Gateway error format

When a request fails, the gateway returns a non-2xx status with an `error` object:

```json
{
  "error": {
    "code": 27,
    "description": "Authentication required: Incorrect credentials"
  }
}
```

Use the numeric `code` for program logic, and the name and description for logs and support requests.

### 18.2 `QiPaymentException`

Every non-2xx response throws `QiPaymentException`:

| Property | Type | Description |
|---|---|---|
| `StatusCode` | `HttpStatusCode` | HTTP status, e.g. `400`, `500`. |
| `Code` | `int?` | The gateway's numeric `error.code`. |
| `ErrorCode` | `QiErrorCode?` | `Code` as an enum value, or `null` if absent or undocumented. |
| `Description` | `string?` | The gateway's `error.description`. |
| `RawBody` | `string?` | The raw response body, for logging. |
| `Message` | `string` | e.g. `Qi gateway error 27: Authentication required: Incorrect credentials (HTTP 400).` |

```csharp
try
{
    await qi.RefundPaymentAsync(new RefundPayment.Request { PaymentId = paymentId, Amount = 5_000m });
}
catch (QiPaymentException ex) when (ex.ErrorCode == QiErrorCode.RefundsNotAllowed)
{
    // tell the user this payment can't be refunded
}
catch (QiPaymentException ex) when (ex.ErrorCode is QiErrorCode.InternalSystemError or QiErrorCode.ExternalSystemError)
{
    // temporary problem on the gateway side: retry later (the SDK uses a new requestId each call)
}
catch (QiPaymentException ex)
{
    logger.LogError("Qi error {Code} {Description}: {Body}", ex.Code, ex.Description, ex.RawBody);
    throw;
}
```

### 18.3 Other exceptions

| Exception | Cause |
|---|---|
| `ArgumentNullException` | A `null` request was passed. |
| `ArgumentException` | Neither or both of `PaymentId` / `PaymentRequestId` were set, or `BlockToken.Request.Token` is empty. |
| `HttpRequestException` | Network failure (DNS, connection refused, TLS). |
| `TaskCanceledException` | The call exceeded `Timeout`, or your `CancellationToken` was cancelled. |
| `JsonException` | A request contained an enum set to `Unknown`, or `ParseWebhook` got invalid JSON. |
| `FormatException` / `CryptographicException` | `PrivateKey` or `GatewayPublicKey` is in the wrong format (see [7.1](#71-key-format)). |
| `InvalidOperationException` | `VerifyWebhookSignature` was called without `GatewayPublicKey`. |

> **Timeouts on create:** if `CreatePaymentAsync` times out, the payment may still have been created. Look it up with `GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentRequestId = ... })` before trying again. To do this, set `RequestId` yourself (a new UUID) and store it before calling.

### 18.4 Error codes (`QiErrorCode`)

| Code | `QiErrorCode` | Gateway name | Meaning |
|---|---|---|---|
| 1 | `OrderAlreadyExists` | ORDER_ALREADY_EXISTS | An order with the same identifier already exists. |
| 2 | `OrderNotFound` | ORDER_NOT_FOUND | No order was found for the identifier. |
| 3 | `OrderAlreadyCancelled` | ORDER_ALREADY_CANCELLED | The order has already been cancelled. |
| 4 | `NoCompatibleServicesFound` | NO_COMPATIBLE_SERVICES_FOUND | No service compatible with the request was found. |
| 5 | `CanNotProcessRequest` | CAN_NOT_PROCESS_REQUEST | The request couldn't be processed. |
| 6 | `RequisitesNotFound` | REQUISITES_NOT_FOUND | The requested requisites don't exist. |
| 7 | `RequisitesAlreadyExists` | REQUISITES_ALREADY_EXISTS | Requisites with the same details already exist. |
| 8 | `CanNotCreateNewRequisites` | CAN_NOT_CREATE_NEW_REQUISITES | New requisites couldn't be created. |
| 9 | `TerminalNotFound` | TERMINAL_NOT_FOUND_EXCEPTION | The terminal (`X-Terminal-Id`) wasn't found. |
| 10 | `PaymentAlreadyExists` | PAYMENT_ALREADY_EXISTS | A payment with the same identifier exists; usually a reused `requestId`. |
| 11 | `MaxNumberOfPaymentsForOrderExceeded` | MAX_NUMBER_OF_PAYMENTS_FOR_ORDER_EXCEEDED | The order reached its maximum number of payments. |
| 12 | `PaymentNotFound` | PAYMENT_NOT_FOUND | No payment was found for the identifier. |
| 13 | `UnknownStrategy` | UNKNOWN_STRATEGY | The processing strategy isn't recognized. |
| 14 | `ProcessingImpossible` | PROCESSING_IMPOSSIBLE | The payment can't be processed in its current state. |
| 15 | `CanNotCancelPayment` | CAN_NOT_CANCEL_PAYMENT | The payment can't be cancelled. |
| 16 | `CanNotConfirmPayment` | CAN_NOT_CONFIRM_PAYMENT | The payment can't be confirmed. |
| 17 | `CanNotFinishAuthentication` | CAN_NOT_FINISH_AUTHENTICATION | 3-D Secure authentication couldn't be completed. |
| 18 | `RefundsNotAllowed` | REFUNDS_NOT_ALLOWED | Refunds aren't allowed for this payment. |
| 19 | `PaymentParamsNotFound` | PAYMENT_PARAMS_NOT_FOUND | Required payment parameters weren't found. |
| 20 | `RefundError` | REFUND_ERROR | An error occurred while processing the refund. |
| 21 | `ValidationError` | VALIDATION_ERROR | One or more request fields failed validation. |
| 22 | `IncorrectPaymentState` | INCORRECT_PAYMENT_STATE | The payment isn't in a valid state for this operation. |
| 23 | `InternalSystemError` | INTERNAL_SYSTEM_ERROR | Unexpected internal gateway error. |
| 24 | `ExternalSystemError` | EXTERNAL_SYSTEM_ERROR | An external system returned an error. |
| 26 | `InvalidPaymentFormDomain` | INVALID_PAYMENT_FORM_DOMAIN | The payment form domain is invalid. |
| 27 | `BadCredentials` | BAD_CREDENTIALS | The authentication credentials (or signature) are invalid. |
| 28 | `LimitViolation` | LIMIT_VIOLATION | The operation exceeds a configured limit. |
| 29 | `TransferNotFound` | TRANSFER_NOT_FOUND | No transfer was found for the identifier. |
| 30 | `IncorrectTransferState` | INCORRECT_TRANSFER_STATE | The transfer isn't in a valid state for this operation. |
| 31 | `TokenNotFound` | TOKEN_NOT_FOUND | The payment token doesn't exist. |
| 32 | `TokenProcessNotAllowed` | TOKEN_PROCESS_NOT_ALLOWED | The operation isn't allowed for this token. |
| 33 | `CanNotCancelTransfer` | CAN_NOT_CANCEL_TRANSFER | The transfer can't be cancelled. |
| 34 | `TransferAlreadyExists` | TRANSFER_ALREADY_EXISTS | A transfer with the same identifier exists. |
| 35 | `InvalidTokenType` | INVALID_TOKEN_TYPE | The token type is invalid. |

Code **25** isn't used. If you receive a code not listed here (`ErrorCode == null`), treat it as unexpected and contact Payment Gateway integration support.

---

# Operating

## 19. Sandbox environment and testing

All development and testing happen in the sandbox, which runs the full flow (including 3-D Secure) with test data.

| | |
|---|---|
| **API host** | `https://uat-sandbox-3ds-api.qi.iq/api/v1` (`QiPaymentEnvironments.SandboxUrl`) |
| **Credentials and test cards** | Published on QiCard's [Sandbox Environment](https://developers-gate.qi.iq/docs/api-auth/sandbox-test) page |

QiCard publishes shared test values on that page:

- A test **username, password and terminal ID** for Basic Auth
- A test **card for web payments** and a separate test **card for mobile payments** (card number, CVV, expiry)
- A static **OTP** accepted on any 3-D Secure challenge screen

These values work **only** in the sandbox and may change; always take them from QiCard's page. Never use sandbox credentials in production, or production credentials in the sandbox.

**Receiving webhooks locally:** expose your app over HTTPS with a tunnel (e.g. ngrok or Cloudflare Tunnel) and use the tunnel URL as `NotificationUrl`.

**End-to-end check:**

```csharp
var created = await qi.CreatePaymentAsync(new CreatePayment.Request
{
    Amount = 1_000m,
    Currency = "IQD",
    FinishPaymentUrl = "https://example.com/finish",
    NotificationUrl = "https://<your-tunnel>/webhooks/qi"
});

Console.WriteLine(created.FormUrl);    // open it; pay with the sandbox web test card and the static OTP

var status = await qi.GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentId = created.PaymentId });
Console.WriteLine(status.Status);      // Success after paying

var cancel = await qi.CancelPaymentAsync(new CancelPayment.Request { PaymentId = created.PaymentId });
```

**Suggested test cases:** successful payment; failed 3-D Secure (wrong OTP); cancel before paying; partial and full refund; status lookup by `PaymentRequestId`; webhook received and verified; a webhook with a tampered body rejected.

---

## 20. Usage guidelines and rate limits

Using the API means accepting QiCard's API Terms of Use. The main obligations:

- **License:** a limited, non-exclusive, non-transferable license to use the API. You may not sublicense, rent, lease or resell access.
- **Data and privacy:** use the API lawfully and protect any data you access or transmit through it, in line with QiCard's privacy policy and applicable data protection law.
- **Security:** protect your API credentials. Notify QiCard immediately of any breach or unauthorized access.
- **Fees:** may apply under a separate agreement, with prior notice of changes.
- **Termination:** QiCard may suspend or terminate API access, including for breach of the terms.
- **Changes:** QiCard may modify or deprecate APIs and terms, with notice sent to the email in your API settings.

**Rate limits:** the gateway currently enforces no request limits, but QiCard may introduce them. Limits would apply per integration. Design your integration to back off on errors rather than retrying in tight loops.

---

## 21. Going live checklist

- [ ] Production `BaseUrl`, `TerminalId` and credentials obtained from QiCard
- [ ] Secrets stored outside source control (vault or environment variables)
- [ ] `GatewayPublicKey` configured, and every webhook verified
- [ ] Webhook endpoint public, HTTPS with a valid certificate, returns `200 OK` quickly, and is idempotent
- [ ] Orders marked paid only after a verified webhook and/or Get Payment Status, never on the `finishPaymentUrl` redirect
- [ ] `PaymentId` and `RequestId` stored with every order
- [ ] Errors logged with `Code`, `Description` and `RawBody`
- [ ] Mobile payments created with `AppChannel = true`
- [ ] Tokenization and recurring payments enabled on the production terminal, if used
- [ ] For signature auth: production public key registered with QiCard

---

## 22. Troubleshooting

| Symptom | Likely cause and fix |
|---|---|
| `BadCredentials` (27) on every call | Wrong username/password, or sandbox credentials against production (or the reverse). Check `BaseUrl` matches the credentials. |
| `BadCredentials` only with signature auth | Public key not registered, wrong private key, or a signature string mismatch. Compare `QiSignature.For…` output with QiCard support. See also [section 24](#24-notes-and-limitations). |
| `TerminalNotFound` (9) | Wrong `TerminalId`, or a terminal from another environment. |
| `PaymentAlreadyExists` (10) | A `requestId` was reused, e.g. by an HTTP retry handler. Leave `RequestId` null, or generate a fresh UUID per call. |
| `ValidationError` (21) on create | Missing `FinishPaymentUrl`/`NotificationUrl`, wrong currency code, `Amount` sent with `NonPaymentOperation`, or incomplete `BrowserInfo`. |
| "payment is not in app channel" in the mobile app | The payment was created without `AppChannel = true`. |
| Webhooks never arrive | `NotificationUrl` not public, not HTTPS, or blocked by a firewall or authentication. Test with a tunnel. |
| The same webhook arrives repeatedly | Your endpoint didn't return `200 OK`. |
| `VerifyWebhookSignature` returns `false` | Wrong `GatewayPublicKey`, or the body was modified (re-serialized, trimmed) before verification. Pass the raw body exactly as received. |
| `InvalidOperationException` when verifying | `GatewayPublicKey` isn't configured. |
| `FormatException` / `CryptographicException` at startup or first call | A key is raw PEM or base64-encoded PEM. Convert to base64 DER ([7.1](#71-key-format)). |
| `Status` is `Unknown` | The gateway sent a status this SDK doesn't know yet. Check `GetPaymentStatusAsync` or contact support. |
| Token errors 31/32 | See [16.7](#167-token-error-codes). |

---

# Reference

## 23. SDK API reference

### 23.1 `IQiPaymentService`

| Method | Gateway call | Returns |
|---|---|---|
| `CreatePaymentAsync(CreatePayment.Request)` | `POST /payment` | `CreatePayment.Response` |
| `GetPaymentStatusAsync(GetPaymentStatus.Request)` | `GET /payment/{paymentId}/status` or `GET /payment/status/by/request/{paymentRequestId}` | `GetPaymentStatus.Response` |
| `RefundPaymentAsync(RefundPayment.Request)` | `POST /payment/{paymentId}/refund` or `POST /payment/refund/by/request/{paymentRequestId}` | `RefundPayment.Response` |
| `CancelPaymentAsync(CancelPayment.Request)` | `POST /payment/{paymentId}/cancel` or `POST /payment/cancel/by/request/{paymentRequestId}` | `CancelPayment.Response` |
| `BlockTokenAsync(BlockToken.Request)` | `POST /token/{token}/block` | `BlockToken.Response` |
| `VerifyWebhookSignature(rawBody, signature)` | — (local) | `bool` |
| `ParseWebhook(rawBody)` | — (local) | `PaymentNotification.Request` |

All async methods take an optional `CancellationToken`. For status, refund and cancel, the "by request" path is used when you set `PaymentRequestId` instead of `PaymentId`.

### 23.2 Models (`QiPaymentSdk.Models`)

Each feature is a static class holding its `Request` and `Response` records:

| Feature | Request | Response |
|---|---|---|
| `CreatePayment` | `CreatePayment.Request` | `CreatePayment.Response` |
| `GetPaymentStatus` | `GetPaymentStatus.Request` | `GetPaymentStatus.Response` |
| `RefundPayment` | `RefundPayment.Request` | `RefundPayment.Response` |
| `CancelPayment` | `CancelPayment.Request` | `CancelPayment.Response` |
| `BlockToken` | `BlockToken.Request` | `BlockToken.Response` |
| `PaymentNotification` | `PaymentNotification.Request` (webhook body) | — |

Shared records:

| Record | Purpose |
|---|---|
| `PaymentDetails` | Base of all payment responses and the webhook body ([10.1](#101-paymentdetails-properties)). |
| `CustomerInfo` | Customer details on Create Payment ([11.3](#113-customerinfo)). |
| `PaymentData` | Payment method, e.g. a saved token ([11.4](#114-paymentdata)). |
| `PaymentToken` | Issued saved-card token ([16.4](#164-receive-the-token)). |
| `OperationDetails` | Card network processing details. |
| `CancelOperation` | One cancel attempt. |

### 23.3 Options and setup

| Type | Members |
|---|---|
| `QiPaymentOptions` | See [section 7](#7-configuration). |
| `QiPaymentEnvironments` | `SandboxUrl` |
| `ServiceCollectionExtensions` | `AddQiPayment(QiPaymentOptions)`, `AddQiPayment(IConfiguration)` |
| `QiPaymentService` | `HttpClientName` (`"QiPayment"`); implements `IQiPaymentService` |

### 23.4 Enums

| Enum | Members (gateway value) |
|---|---|
| `PaymentStatus` | `Created` (`CREATED`), `Success` (`SUCCESS`), `Failed` (`FAILED`), `AuthenticationFailed` (`AUTHENTICATION_FAILED`) |
| `TokenType` | `Auth` (`AUTH`), `NonRecur` (`NON_RECUR`), `Unauth` (`UNAUTH`) |
| `PaymentType` | `Card` (`CARD`), `PaymentToken` (`PAYMENT_TOKEN`) |
| `QiErrorCode` | See [18.4](#184-error-codes-qierrorcode) |

`PaymentStatus`, `TokenType` and `PaymentType` also have an `Unknown` (0) member:

- **Reading:** a value the SDK doesn't recognize becomes `Unknown`, so a new status or payment type from the gateway won't break deserialization. A field missing from the JSON is `null`.
- **Sending:** `Unknown` can't be sent. Putting it on a request throws `JsonException`.

### 23.5 `QiSignature` (debugging helper)

| Method | Returns |
|---|---|
| `ForCreatePayment(terminalId, CreatePayment.Request)` | The create signature string. |
| `ForStatus(terminalId, requestId, paymentOrRequestId)` | The status signature string. |
| `ForAmountOperation(terminalId, requestId, amount, currency, paymentOrRequestId)` | The refund/cancel signature string. |
| `ForWebhook(rawBody)` | The webhook verification string. |
| `FormatAmount(amount, currency)` | Amount with the currency's decimals, e.g. `10.000`. |
| `CurrencyDecimals(currency)` | Decimals used for a currency (IQD = 3). |
| `Sign(data, RSA)` / `Verify(data, signature, RSA)` | Raw RSA-SHA256 sign and verify. |

You don't need these in normal use; the service signs and verifies for you.

### 23.6 Conventions

- All models are immutable records with `init` properties. Use `with` to copy and change one.
- A `null` `RequestId` is replaced by a new UUID v4 on every call. If you set it, it must be unique for every request, retries included.
- Properties left `null` aren't sent to the gateway.
- Amounts are `decimal`. Gateway dates are kept as the strings the gateway sends.

---

## 24. Notes and limitations

These are gaps or inconsistencies in QiCard's public documentation, and how the SDK handles them. **Basic Auth is not affected by any of them.**

| Topic | Issue | What the SDK does |
|---|---|---|
| Signed status requests | The status signature includes a `requestId`, but the docs don't say where a `GET` request should carry it. | Sends it as a `?requestId=` query parameter. Confirm with QiCard before relying on signature-only auth for status calls. |
| Create payment signature | The docs list 7 signed fields, but their example string has 8. | Follows the documented field list (7 fields). |
| Block token signature | Not documented. | Signs `terminalId \| requestId \| token`. |
| Block token endpoint | Documented only in tokenization pages that QiCard has since removed. | Implemented as last documented: `POST /token/{token}/block`. |
| Required URLs | Docs mark `finishPaymentUrl` and `notificationUrl` as required. | Lets you omit them; the gateway may answer `ValidationError` (21). |
| Production URL | Not in the public docs. | Set `BaseUrl` to the URL QiCard gives you. |
| Rate limits | Not enforced today; may be added. | No client-side limiting. |
