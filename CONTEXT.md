# DelivR

DelivR is a webhook delivery platform. Its delivery core is designed with production-grade reliability, while its initial product scope is optimized for a self-contained technical demonstration rather than commercial operation.

## Language

**DelivR**:
The product that receives, preserves, routes, and delivers webhook events to configured destinations.

**Organization**:
The tenant that owns **Projects** and groups its authorized **Members**.
_Avoid_: Account, workspace

**Member**:
A **User** acting within an **Organization** through a **Membership**.
_Avoid_: Organization user

**Membership**:
The association that grants a **User** access to an **Organization**.
_Avoid_: Organization access

**User**:
A person who can authenticate with DelivR and participate in one or more **Organizations**.
_Avoid_: Account

**Demo Session**:
An isolated, temporary environment in which an anonymous visitor can exercise DelivR with bounded data and the built-in **Destination Simulator**.
_Avoid_: Demo account, trial organization

**Destination**:
An HTTP receiver to which DelivR sends a **Delivery**.
_Avoid_: Endpoint, target

**Destination Simulator**:
The receiver controlled by DelivR that a **Demo Session** uses to produce configured success, permanent failure, retryable failure, timeout, and retry-delay behavior.
_Avoid_: Mock endpoint, test server

**Project**:
A boundary inside an **Organization** that contains related **Sources**, **Destinations**, and **Routes**.
_Avoid_: Application, workspace

**Source**:
The ingress identity through which DelivR receives **Events** for a **Project**.
_Avoid_: Webhook endpoint, producer

**Route**:
A same-**Project** association that directs future **Events** from a **Source** to a **Destination**.
_Avoid_: Subscription, mapping

**Event**:
An immutable webhook message accepted by DelivR from a **Source**, whether or not an active **Route** produces a **Delivery**.
_Avoid_: Webhook, request

**Delivery**:
The durable work and history for sending one **Event** to one **Destination**.
_Avoid_: Job, task

**Owner**:
The **Member** with full authority over an **Organization**.
_Avoid_: Administrator

**Idempotency Key**:
A value supplied for an **Event** that uniquely identifies it within its **Source** for the duration of the event's retention.
_Avoid_: Deduplication key

**Attempt**:
The immutable record of one transmission started for a **Delivery**, including transmissions whose outcome remains unknown.
_Avoid_: Try, request log

**Lease**:
The temporary, exclusive right of a worker to process a **Delivery**, guarded by a unique token and an expiration time.
_Avoid_: Lock, reservation

**Replay**:
A manual action that creates a new **Delivery** linked to an earlier **Delivery** while preserving both histories.
_Avoid_: Retry, reset

**Signing Secret**:
A confidential value shared with a **Destination** so it can authenticate an outbound **Delivery** from DelivR.
_Avoid_: API key, password

**Paused Delivery**:
A **Delivery** whose **Destination** is inactive and which retains its history but is not eligible for processing until that destination is reactivated.
_Avoid_: Retrying delivery, cancelled delivery

**Archived Configuration**:
A **Project**, **Source**, or **Destination** removed from active use while retained so that historical **Events** and **Deliveries** remain interpretable.
_Avoid_: Deleted configuration
