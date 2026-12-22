import { AuthLayout } from "@/components/layout/AuthLayout";
import Button from "@/components/ui/Button";
import Input from "@/components/ui/Input";
import { authService } from "@/services/auth.service";
import { appToast } from "@/utils/toast";
import { Mail } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useMutation } from "@tanstack/react-query";

function validateEmail(email: string): boolean {
  const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
  return emailRegex.test(email);
}

export function SendOtpPage() {
  const [email, setEmail] = useState('');
  const [fieldError, setFieldError] = useState('');
  const navigate = useNavigate();

  const sendOtpMutation = useMutation({
    mutationFn: authService.sendOtp,
    onSuccess: (_data, sentEmail) => {
      appToast.success('Đã gửi mã OTP về email của bạn. Vui lòng kiểm tra hộp thư (kể cả mục Spam).');
      navigate('/reset-password', { state: { email: sentEmail, sentAt: Date.now() } });
    },
  });

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const cleanEmail = email.trim();
    if (!validateEmail(cleanEmail)) {
      setFieldError('Vui lòng nhập địa chỉ email hợp lệ.');
      return;
    }
    setFieldError('');
    sendOtpMutation.mutate(cleanEmail);
  };

  return (
    <AuthLayout title="Đặt lại mật khẩu" subtitle="Nhập email tài khoản để nhận mã OTP khôi phục.">
      <form onSubmit={handleSubmit} className="space-y-4">
        <Input
          label="Email"
          type="email"
          placeholder="you@example.com"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          error={fieldError}
          fullWidth
          autoComplete="email"
          disabled={sendOtpMutation.isPending}
          leftIcon={<Mail size={16} />}
        />
        <Button type="submit" variant="primary" size="lg" fullWidth isLoading={sendOtpMutation.isPending}>
          Gửi OTP
        </Button>
        <div className="pt-1 text-center">
          <Link to="/login" className="text-sm font-medium text-orange-500 hover:text-orange-600">
            Quay lại đăng nhập
          </Link>
        </div>
      </form>
    </AuthLayout>
  );
}
