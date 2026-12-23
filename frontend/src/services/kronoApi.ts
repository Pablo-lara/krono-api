const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5283').replace(/\/+$/, '');

export type PlanCode = 'pass_15d' | 'pass_30d';

export interface UserAccessResponse {
    userId: string;
    email: string;
    hasActivePass: boolean;
    planCode: string | null;
    expiresAt: string | null;
}

export interface CheckoutResponse {
    paymentId: string;
    planCode: PlanCode;
    days: number;
    amount: number;
    status: string;
    pixPayload: string | null;
    pixEncodedImageBase64: string | null;
}

export interface AnalysisStatusResponse {
    analysisId: string;
    isUnlocked: boolean;
    expiresAt: string | null;
}

function authHeaders(idToken: string): HeadersInit {
    return {
        Authorization: `Bearer ${idToken}`,
        'Content-Type': 'application/json',
    };
}

export async function fetchMyAccess(idToken: string): Promise<UserAccessResponse> {
    const res = await fetch(`${API_BASE}/api/me/access`, {
        headers: { Authorization: `Bearer ${idToken}` },
    });
    if (!res.ok) throw new Error('Falha ao consultar passe ativo.');
    return res.json();
}

export async function createPixCheckout(
    idToken: string,
    payload: { analysisId?: string; planCode: PlanCode; name: string; cpfCnpj: string }
): Promise<CheckoutResponse> {
    const res = await fetch(`${API_BASE}/api/payments/checkout`, {
        method: 'POST',
        headers: authHeaders(idToken),
        body: JSON.stringify(payload),
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error ?? 'Erro ao gerar cobrança Pix.');
    return data;
}

export async function fetchAnalysisStatus(
    idToken: string,
    analysisId: string
): Promise<AnalysisStatusResponse> {
    const res = await fetch(`${API_BASE}/api/analyses/${analysisId}/status`, {
        headers: { Authorization: `Bearer ${idToken}` },
    });
    if (!res.ok) throw new Error('Erro ao verificar status da análise.');
    return res.json();
}

export async function downloadResumePdf(idToken: string, analysisId: string): Promise<void> {
    const res = await fetch(`${API_BASE}/api/analyses/${analysisId}/resume.pdf`, {
        headers: { Authorization: `Bearer ${idToken}` },
    });
    if (res.status === 403) {
        throw new Error('Passe inativo ou expirado. Ative o passe de 15 ou 30 dias.');
    }
    if (!res.ok) {
        throw new Error('Não foi possível baixar o PDF.');
    }
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `curriculo-krono-${analysisId}.pdf`;
    a.click();
    URL.revokeObjectURL(url);
}