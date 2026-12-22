// src/pages/LoginPage.tsx
import { useState, useCallback, useEffect } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { AxiosError } from 'axios';
import { Mail, Lock, Eye, EyeOff } from 'lucide-react';
import { AuthLayout } from '@/components/layout/AuthLayout';
import Input from '@/components/ui/Input';
import Button from '@/components/ui/Button';
import { authService } from '@/services/auth.service';
import type { ApiErrorResponse, LoginFormData, LoginErrors } from '@/types';


function validateLogin(data: LoginFormData): LoginErrors {
  const errors: LoginErrors = {};
  if (!data.email.trim()) {
    errors.email = 'Vui lòng nhập email';
  } else if (!/^\S+@\S+\.\S+$/.test(data.email)) {
    errors.email = 'Email không hợp lệ';
  }
  if (!data.password) {
    errors.password = 'Vui lòng nhập mật khẩu';
  } else if (data.password.length < 6) {
    errors.password = 'Mật khẩu tối thiểu 6 ký tự';
  }
  return errors;
}

// Map errorCode backend -> field lỗi tương ứng trên form
function mapErrorToFormErrors(errorCode: string | null, message: string | null): LoginErrors {
  const fallbackMessage = message || 'Đã xảy ra lỗi, vui lòng thử lại';
  switch (errorCode) {
    case 'INVALID_INPUT':
      return { form: fallbackMessage };
    case 'USER_NOT_FOUND':
      return { email: fallbackMessage };
    case 'USER_INACTIVE':
      return { form: fallbackMessage };
    case 'INVALID_PASSWORD':
      // Không tiết lộ email tồn tại hay không -> hiện lỗi chung ở form, không gắn riêng field password
      return { form: fallbackMessage };
    default:
      return { form: fallbackMessage };
  }
}

const REMEMBER_EMAIL_KEY = 'rememberedLoginEmail';
const REMEMBER_ME_KEY = 'rememberLoginFlag';

export function LoginPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const locationState = location.state as { returnTo?: unknown; email?: unknown } | null;
  const requestedPath = locationState?.returnTo;
  const prefilledEmail = typeof locationState?.email === 'string' ? locationState.email.trim() : '';
  const returnTo = typeof requestedPath === 'string'
    && requestedPath.startsWith('/')
    && !requestedPath.startsWith('//')
    ? requestedPath
    : '/';
  const [formData, setFormData] = useState<LoginFormData>(() => {
    if (prefilledEmail) return { email: prefilledEmail, password: '' };
    if (typeof window === 'undefined') return { email: '', password: '' };
    return {
      email: localStorage.getItem(REMEMBER_EMAIL_KEY) ?? '',
      password: '',
    };
  });
  const [errors, setErrors] = useState<LoginErrors>({});
  const [showPassword, setShowPassword] = useState(false);
  const [rememberMe, setRememberMe] = useState(() => {
    if (typeof window === 'undefined') return false;
    return localStorage.getItem(REMEMBER_ME_KEY) === 'true';
  });
  const [isLoading, setIsLoading] = useState(false);

  useEffect(() => {
    if (typeof window === 'undefined') return;

    if (rememberMe) {
      const trimmedEmail = formData.email.trim();
      localStorage.setItem(REMEMBER_EMAIL_KEY, trimmedEmail);
      localStorage.setItem(REMEMBER_ME_KEY, 'true');
      return;
    }

    localStorage.removeItem(REMEMBER_EMAIL_KEY);
    localStorage.setItem(REMEMBER_ME_KEY, 'false');
  }, [formData.email, rememberMe]);

  const handleChange = useCallback(
    (field: keyof LoginFormData) => (e: React.ChangeEvent<HTMLInputElement>) => {
      setFormData((prev) => ({ ...prev, [field]: e.target.value }));
      setErrors((prev) => ({ ...prev, [field]: undefined, form: undefined }));
    },
    []
  );

  const handleSubmit = useCallback(
    async (e: React.FormEvent) => {
      e.preventDefault();
      if (isLoading) return; // chặn double submit

      const validationErrors = validateLogin(formData);
      if (Object.keys(validationErrors).length > 0) {
        setErrors(validationErrors);
        return;
      }

      setIsLoading(true);
      setErrors({});
      try {
        const {user} = await authService.login({
          email: formData.email.trim(),
          password: formData.password,
        });
         if (user?.roles.includes('Admin')) {
           navigate('/admin', { replace: true });
         } else {
           navigate(returnTo, { replace: true });
         }
      } catch (err) {
        const apiError = err as Partial<AxiosError<ApiErrorResponse>> & Partial<ApiErrorResponse> & {
          response?: { data?: ApiErrorResponse };
          errorCode?: string | null;
          message?: string | null;
        };

        const errorPayload = apiError.response?.data ?? apiError;
        const errorCode = errorPayload?.errorCode ?? null;
        const message = errorPayload?.message ?? null;

        // Không có response hoặc không có payload -> lỗi network/timeout/server down
        if (!errorPayload || (!errorCode && !message && !apiError.response)) {
          setErrors({ form: 'Không thể kết nối tới máy chủ. Vui lòng kiểm tra mạng và thử lại.' });
          setFormData((prev) => ({ ...prev, password: '' }));
          return;
        }

        setErrors(mapErrorToFormErrors(errorCode, message));

        // Xóa password sau khi login sai để tránh lộ trên màn hình
        if (errorCode === 'INVALID_PASSWORD' || errorCode === 'USER_NOT_FOUND') {
          setFormData((prev) => ({ ...prev, password: '' }));
        }
      } finally {
        setIsLoading(false);
      }
    },
    [formData, navigate, isLoading, returnTo]
  );

  return (
    <AuthLayout title="Đăng nhập" subtitle="Chào mừng quay lại! Đăng nhập để tiếp tục đặt món.">
      <form onSubmit={handleSubmit} className="space-y-4" noValidate>
        {errors.form && (
          <div
            role="alert"
            className="rounded-xl border border-red-100 bg-red-50 px-3.5 py-2.5 text-sm text-red-600"
          >
            {errors.form}
          </div>
        )}

        <Input
          label="Email"
          type="email"
          placeholder="you@example.com"
          value={formData.email}
          onChange={handleChange('email')}
          error={errors.email}
          leftIcon={<Mail size={16} />}
          fullWidth
          autoComplete="email"
          disabled={isLoading}
        />

        <Input
          label="Mật khẩu"
          type={showPassword ? 'text' : 'password'}
          placeholder="••••••••"
          value={formData.password}
          onChange={handleChange('password')}
          error={errors.password}
          leftIcon={<Lock size={16} />}
          rightIcon={showPassword ? <EyeOff size={16} /> : <Eye size={16} />}
          onRightIconClick={() => setShowPassword((prev) => !prev)}
          fullWidth
          autoComplete="current-password"
          disabled={isLoading}
        />

        <div className="flex items-center justify-between pt-0.5">
          <label className="flex cursor-pointer items-center gap-2 text-sm text-slate-600">
            <input
              type="checkbox"
              checked={rememberMe}
              onChange={(e) => setRememberMe(e.target.checked)}
              className="h-4 w-4 rounded border-slate-300 text-orange-500 focus:ring-orange-500/30"
              disabled={isLoading}
            />
            Ghi nhớ đăng nhập
          </label>
          <Link to="/send-otp" className="text-sm font-medium text-orange-500 hover:text-orange-600">
            Quên mật khẩu?
          </Link>
        </div>

        <Button type="submit" variant="primary" size="lg" fullWidth isLoading={isLoading}>
          Đăng nhập
        </Button>

        <p className="pt-1 text-center text-sm text-slate-500">
          Chưa có tài khoản?{' '}
          <Link to="/register" className="font-semibold text-orange-500 hover:text-orange-600">
            Đăng ký ngay
          </Link>
        </p>
      </form>
    </AuthLayout>
  );
}