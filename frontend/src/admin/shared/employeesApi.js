import { apiRequest } from '../../shared/apiClient.js';
import { createIdempotencyKey as newEmployeeCreateKey } from '../../shared/idempotencyKey.js';

export { newEmployeeCreateKey };

export const employeesApi = {
  async getRoles() {
    return await apiRequest('/admin/roles/options', { method: 'GET' });
  },

  async getAll({ signal } = {}) {
    return await apiRequest('/employees', { method: 'GET', signal });
  },

  async getById(employeeId) {
    return await apiRequest(`/employees/${employeeId}`, { method: 'GET' });
  },

  async create(data, idempotencyKey) {
    return await apiRequest('/employees', {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey },
      body: data
    });
  },

  async update(employeeId, data, idempotencyKey = newEmployeeCreateKey()) {
    return await apiRequest(`/employees/${employeeId}`, {
      method: 'PUT',
      headers: { 'Idempotency-Key': idempotencyKey },
      body: data
    });
  },

  async lock(employeeId, idempotencyKey = newEmployeeCreateKey()) {
    return await apiRequest(`/employees/${employeeId}/lock`, {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey }
    });
  },

  async unlock(employeeId, idempotencyKey = newEmployeeCreateKey()) {
    return await apiRequest(`/employees/${employeeId}/unlock`, {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey }
    });
  },

  async changePassword(data, idempotencyKey = newEmployeeCreateKey()) {
    return await apiRequest('/auth/change-password', {
      method: 'POST',
      headers: { 'Idempotency-Key': idempotencyKey },
      body: data
    });
  }
};
