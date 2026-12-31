import type { Role } from './role.models';

/** LoginRequestDto / LoginResponseDto(TOKEN, EXPIRESAT) from Auth.cs. */
export interface LoginRequestDto {
  email: string;
  password: string;
}

export interface LoginResponseDto {
  token: string;
  expiresAt: string;
}

/** RegisterRequestDto / RegisterResponseDto. No token: the address must be confirmed before signing in. */
export interface RegisterRequestDto {
  email: string;
  password: string;
  confirmPassword: string;
  fullName: string;
  phoneNumber: string;
}

export interface ResetPasswordRequestDto {
  token: string;
  password: string;
  confirmPassword: string;
}

export interface MessageResponseDto {
  message: string;
}

export interface RegisterResponseDto {
  fullName: string;
  email: string;
  role: Role;
  /** False when the mail server refused the verification code. */
  emailSent: boolean;
}
