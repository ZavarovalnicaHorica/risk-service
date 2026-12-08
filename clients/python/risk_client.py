"""TLS gRPC client for the RiskService assessment contract."""

import math

import grpc
import risk_assessment_pb2 as contract
import risk_assessment_pb2_grpc as service


_MAX_REASONS = 50
_MAX_TEXT_UNITS = 500
_MAX_AUTOMATIC_AMOUNT = 30_000
_MAX_AUTOMATIC_SCORE = 20

_TIMEOUT = ("RISK_TIMEOUT", "The risk assessment deadline elapsed.")
_UNAVAILABLE = ("RISK_UNAVAILABLE", "The risk assessment service is unavailable.")
_ACCESS_DENIED = ("RISK_ACCESS_DENIED", "The risk assessment service denied access.")
_REQUEST_REJECTED = ("RISK_REQUEST_REJECTED", "The risk assessment service rejected the request.")
_INVALID_RESPONSE = ("RISK_INVALID_RESPONSE", "The risk assessment service returned an invalid response.")
_CALL_FAILED = ("RISK_CALL_FAILED", "The risk assessment call failed.")

_FAILURES_BY_STATUS = {
    grpc.StatusCode.DEADLINE_EXCEEDED: _TIMEOUT,
    grpc.StatusCode.UNAVAILABLE: _UNAVAILABLE,
    grpc.StatusCode.UNAUTHENTICATED: _ACCESS_DENIED,
    grpc.StatusCode.PERMISSION_DENIED: _ACCESS_DENIED,
    grpc.StatusCode.INVALID_ARGUMENT: _REQUEST_REJECTED,
    grpc.StatusCode.FAILED_PRECONDITION: _REQUEST_REJECTED,
    grpc.StatusCode.OUT_OF_RANGE: _REQUEST_REJECTED,
}


class RiskReviewRequired(RuntimeError):
    """The caller must route the claim to review without an assessment score."""

    def __init__(self, code: str, message: str):
        super().__init__(message)
        self.code = code


class RiskGrpcClient:
    def __init__(
        self,
        target: str,
        token: str,
        *,
        timeout_seconds: float = 2.0,
        root_certificates: bytes | None = None,
    ):
        if not math.isfinite(timeout_seconds) or timeout_seconds <= 0:
            raise ValueError("timeout_seconds must be finite and positive.")
        if not token or any(char.isspace() for char in token):
            raise ValueError("Provide a nonempty bearer token without whitespace.")

        tls = grpc.ssl_channel_credentials(root_certificates=root_certificates)
        bearer = grpc.access_token_call_credentials(token)
        credentials = grpc.composite_channel_credentials(tls, bearer)
        self._channel = grpc.secure_channel(target, credentials, options=(("grpc.enable_retries", 0),))
        self._stub = service.RiskAssessmentServiceStub(self._channel)
        self._timeout_seconds = timeout_seconds

    def evaluate(self, request: contract.EvaluateRiskRequest) -> contract.EvaluateRiskResponse:
        try:
            response = self._stub.EvaluateRisk(request, timeout=self._timeout_seconds)
        except grpc.RpcError as error:
            status = error.code() if hasattr(error, "code") else None
            raise RiskReviewRequired(*_FAILURES_BY_STATUS.get(status, _CALL_FAILED)) from None

        if not _is_valid_assessment(request, response):
            raise RiskReviewRequired(*_INVALID_RESPONSE)
        return response

    def close(self) -> None:
        self._channel.close()


def _is_valid_assessment(
    request: contract.EvaluateRiskRequest, response: contract.EvaluateRiskResponse
) -> bool:
    if not (
        response.HasField("score_hundredths")
        and response.HasField("score")
        and 0 <= response.score_hundredths <= 100
        and response.score == response.score_hundredths / 100
        and _is_bounded_text(response.rules_version)
        and 0 < len(response.reasons) <= _MAX_REASONS
        and all(_is_valid_reason(reason) for reason in response.reasons)
        and response.HasField("auto_eligible")
        and response.HasField("policy") == request.HasField("policy")
        and response.policy == request.policy
        and response.HasField("evidence") == request.HasField("evidence")
        and response.evidence == request.evidence
    ):
        return False

    if response.recommendation == contract.RISK_RECOMMENDATION_MANUAL_REVIEW:
        return not response.auto_eligible
    if response.recommendation != contract.RISK_RECOMMENDATION_AUTO_ELIGIBLE:
        return False

    return (
        response.auto_eligible
        and response.score_hundredths <= _MAX_AUTOMATIC_SCORE
        and request.amount.currency_code == "EUR"
        and 0 < request.amount.amount_minor_units <= _MAX_AUTOMATIC_AMOUNT
        and request.policy.policy_valid
        and request.policy.covered
        and request.evidence.evidence_present
        and request.evidence.documents_complete
        and request.evidence.evidence_verified
    )


def _is_valid_reason(reason: contract.RiskReason) -> bool:
    return (
        bool(reason.code.strip())
        and bool(reason.description.strip())
        and _is_bounded_text(f"{reason.code}: {reason.description}")
    )


def _is_bounded_text(value: str) -> bool:
    # ClaimsService and ReviewService measure string limits in UTF-16 units.
    return bool(value.strip()) and len(value.encode("utf-16-le")) <= 2 * _MAX_TEXT_UNITS
