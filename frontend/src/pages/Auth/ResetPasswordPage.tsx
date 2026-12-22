import { AuthLayout } from "@/components/layout/AuthLayout";
import Button from "@/components/ui/Button";
import Input from "@/components/ui/Input";
import { authService } from "@/services/auth.service";
import type { ResetPasswordFormData, ResetPasswordErrors } from "@/types";
import { appToast } from "@/utils/toast";
import { useMutation } from "@tanstack/react-query";
import { Eye, EyeOff, Lock, Mail, RefreshCw, ShieldCheck } from "lucide-react";
import React, { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useLocation } from "react-router-dom";

const RESEND_COOLDOWN_SECONDS = 60;

function validateResetPassword(data: ResetPasswordFormData): ResetPasswordErrors {
  const errors: ResetPasswordErrors = {};
  const cleanEmail = data.email?.trim() ?? "";
  if (!cleanEmail) {
    errors.email = "Vui lòng nhập email";
  } else if (!/^\S+@\S+\.\S+$/.test(cleanEmail)) {
    errors.email = "Email không hợp lệ";
  }
  if (!data.otp?.trim()) {
    errors.otp = "Vui lòng nhập mã OTP";
  }
  if (!data.password) {
    errors.newPassword = "Vui lòng nhập mật khẩu mới";
  } else if (data.password.length < 6) {
    errors.newPassword = "Mật khẩu mới tối thiểu 6 ký tự";
  }
  if (data.password !== data.confirmPassword) {
    errors.confirmNewPassword = "Mật khẩu xác nhận không khớp";
  }
  return errors;
}

export const ResetPasswordPage = () => {
  const navigate = useNavigate();
  const location = useLocation();
  const state = (location.state as { email?: string; sentAt?: number } | null) ?? null;
  const initialEmail = state?.email ?? "";

  const [formData, setFormData] = useState<ResetPasswordFormData>({
    email: initialEmail,
    otp: "",
    password: "",
    confirmPassword: "",
  });
  const [errors, setErrors] = useState<ResetPasswordErrors>({});
  const [showPassword, setShowPassword] = useState(false);
  const [resendCooldown, setResendCooldown] = useState<number>(() => {
    if (!state?.sentAt) return 0;
    const elapsed = Math.floor((Date.now() - state.sentAt) / 1000);
    return Math.max(0, RESEND_COOLDOWN_SECONDS - elapsed);
  });

  useEffect(() => {
    if (resendCooldown <= 0) return;
    const timer = window.setInterval(() => {
      setResendCooldown((prev) => (prev <= 1 ? 0 : prev - 1));
    }, 1000);
    return () => window.clearInterval(timer);
  }, [resendCooldown]);

  const handleChange = useCallback(
    (field: keyof ResetPasswordFormData) => (e: React.ChangeEvent<HTMLInputElement>) => {
      setFormData((prev) => ({ ...prev, [field]: e.target.value }));
      setErrors((prev) => ({ ...prev, [field]: undefined, form: undefined }));
    },
    []
  );

  const resetPasswordMutation = useMutation({
    mutationFn: (variables: { email: string; otp: string; password: string }) =>
      authService.resetPassword(variables.email, variables.otp, variables.password),
    onSuccess: (_data, variables) => {
      appToast.success("Đặt lại mật khẩu thành công. Bạn có thể đăng nhập bằng mật khẩu mới.");
      navigate("/login", { replace: true, state: { email: variables.email } });
    },
  });

  const resendOtpMutation = useMutation({
    mutationFn: authService.sendOtp,
    onSuccess: () => {
      setResendCooldown(RESEND_COOLDOWN_SECONDS);
      appToast.success("Đã gửi lại mã OTP mới về email của bạn.");
    },
  });

  const handleSubmit = useCallback(
    (e: React.FormEvent) => {
      e.preventDefault();
      if (resetPasswordMutation.isPending) return;

      const validationErrors = validateResetPassword(formData);
      if (Object.keys(validationErrors).length > 0) {
        setErrors(validationErrors);
        return;
      }
      setErrors({});

      resetPasswordMutation.mutate({
        email: (formData.email ?? "").trim(),
        otp: (formData.otp ?? "").trim(),
        password: formData.password ?? "",
      });
    },
    [formData, resetPasswordMutation]
  );

  const handleResendOtp = () => {
    const cleanEmail = (formData.email ?? "").trim();
    if (!/^\S+@\S+\.\S+$/.test(cleanEmail)) {
      setErrors((prev) => ({ ...prev, email: "Vui lòng nhập email hợp lệ để gửi lại OTP" }));
      return;
    }
    if (resendCooldown > 0 || resendOtpMutation.isPending) return;
    resendOtpMutation.mutate(cleanEmail);
  };

  return (
    <AuthLayout title="Đặt lại mật khẩu" subtitle="Nhập email, mã OTP và mật khẩu mới của bạn.">
      <form className="space-y-4" noValidate onSubmit={handleSubmit}>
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
          placeholder="Nhập email của bạn"
          value={formData.email}
          onChange={handleChange("email")}
          error={errors.email}
          leftIcon={<Mail size={16} />}
          disabled={resetPasswordMutation.isPending}
          fullWidth
        />
        <div>
          <Input
            label="Mã OTP"
            type="text"
            inputMode="numeric"
            placeholder="Nhập mã OTP gồm 6 chữ số"
            value={formData.otp}
            onChange={handleChange("otp")}
            error={errors.otp}
            disabled={resetPasswordMutation.isPending}
            fullWidth
            leftIcon={<ShieldCheck size={16} />}
          />
          <div className="mt-1.5 flex justify-end">
            <button
              type="button"
              onClick={handleResendOtp}
              disabled={resendCooldown > 0 || resendOtpMutation.isPending}
              className="inline-flex items-center gap-1 text-xs font-semibold text-orange-600 transition hover:text-orange-700 disabled:cursor-not-allowed disabled:text-slate-400"
            >
              <RefreshCw size={12} className={resendOtpMutation.isPending ? "animate-spin" : ""} />
              {resendOtpMutation.isPending
                ? "Đang gửi lại..."
                : resendCooldown > 0
                  ? `Gửi lại OTP sau ${resendCooldown}s`
                  : "Gửi lại mã OTP"}
            </button>
          </div>
        </div>
        <Input
          label="Mật khẩu mới"
          type={showPassword ? "text" : "password"}
          placeholder="Nhập mật khẩu mới (tối thiểu 6 ký tự)"
          value={formData.password}
          onChange={handleChange("password")}
          error={errors.newPassword}
          disabled={resetPasswordMutation.isPending}
          fullWidth
          leftIcon={<Lock size={16} />}
          rightIcon={showPassword ? <EyeOff size={16} /> : <Eye size={16} />}
          onRightIconClick={() => setShowPassword((prev) => !prev)}
        />
        <Input
          label="Xác nhận mật khẩu mới"
          type={showPassword ? "text" : "password"}
          placeholder="Xác nhận mật khẩu mới"
          value={formData.confirmPassword}
          onChange={handleChange("confirmPassword")}
          error={errors.confirmNewPassword}
          disabled={resetPasswordMutation.isPending}
          fullWidth
          leftIcon={<Lock size={16} />}
          rightIcon={showPassword ? <EyeOff size={16} /> : <Eye size={16} />}
          onRightIconClick={() => setShowPassword((prev) => !prev)}
        />
        <Button
          type="submit"
          variant="primary"
          size="lg"
          fullWidth
          isLoading={resetPasswordMutation.isPending}
        >
          Đặt lại mật khẩu
        </Button>
        <div className="pt-1 text-center">
          <Link to="/login" className="text-sm font-semibold text-orange-500 hover:text-orange-600">
            Quay lại đăng nhập
          </Link>
        </div>
      </form>
    </AuthLayout>
  );
};
