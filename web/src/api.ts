import { useEffect, useState } from 'react'

export const statuses = ['New', 'Paid', 'Shipped', 'Cancelled'] as const

export type OrderRow = {
  id: number
  customer: string
  orderDate: string
  status: (typeof statuses)[number]
  total: number
}
export type OrderPage = { orders: OrderRow[]; hasNext: boolean }
export type OrderDetails = OrderRow & {
  lines: { lineNo: number; product: string; quantity: number; unitPrice: number; lineTotal: number }[]
}
export type CategorySales = { category: string; units: number; revenue: number }

/** Loads a URL and cancels the request when the URL changes. Keeps the old data on screen while loading. */
export function useApi<T>(url: string) {
  const [state, setState] = useState<{ url?: string; data?: T; error?: string }>({})
  useEffect(() => {
    const request = new AbortController()
    fetch(url, { signal: request.signal })
      .then(async (response) => {
        const body = await response.json().catch(() => null)
        if (response.ok) return setState({ url, data: body })
        const details = body?.errors ? Object.values<string[]>(body.errors).flat().join(' ') : null
        setState({ url, error: details ?? (response.status === 404 ? 'Not found.' : 'The server could not answer. Try again.') })
      })
      .catch(() => {
        if (!request.signal.aborted) setState({ url, error: 'Could not reach the server. Try again.' })
      })
    return () => request.abort()
  }, [url])
  return { data: state.data, error: state.url === url ? state.error : undefined, loading: state.url !== url }
}

export const money = (value: number) => value.toLocaleString('en-US', { style: 'currency', currency: 'USD' })
export const date = (value: string) => new Date(value).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })
